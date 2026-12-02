using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using NUnit.Framework;
using Platform.Shared.Testing;
using TurnBasedGame.Contracts.IdentityService;
using TurnBasedGame.IdentityService.Domain.Entities;
using TurnBasedGame.IdentityService.Domain.Errors;

namespace TurnBasedGame.IdentityService.Integration.Tests;

/// <summary>
/// A password changed on this service's page, signed in here: the current password is asked, the new one keeps the
/// password rule and differs from it. The change ends whatever the account was signed in with elsewhere — this service's
/// other sign-ins at once, the apps' tokens revoked — while the browser that made it stays signed in; a refused change
/// changes nothing.
/// </summary>
[TestFixture]
public sealed class PasswordChangeTests : IdentityIntegrationTestBase
{
    private const string PasswordPage = "/account/password";
    private const string NewPassword = "another-test-passphrase";

    [Test]
    public async Task ChangingThePassword_ShouldTakeTheNewOne_AndRefuseTheOld()
    {
        TestLog.Arrange("a player signed in here");
        var (client, email, _, _) = await SignedInAsync("changes");

        TestLog.Act("the player changes the password");
        var changed = await ChangePasswordAsync(client, Password, NewPassword);

        TestLog.Assert("back on the page, which says so; the old password no longer signs in, the new one does");
        changed.StatusCode.Should().Be(HttpStatusCode.Redirect, await changed.Content.ReadAsStringAsync());
        changed.Headers.Location!.OriginalString.Should().Be($"{PasswordPage}?changed=true");
        (await client.GetStringAsync(changed.Headers.Location)).Should().Contain("Your password is changed.");
        (await PostLoginAsync(CreateClient(), email, Password)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await PostLoginAsync(CreateClient(), email, NewPassword)).StatusCode.Should().Be(HttpStatusCode.Redirect);
    }

    [Test]
    public async Task ChangingThePassword_ShouldEndEveryOtherSignInHere_AndKeepThisBrowsers()
    {
        TestLog.Arrange("one account signed in here in two browsers");
        var (thisBrowser, email, _, _) = await SignedInAsync("two-browsers");
        var otherBrowser = CreateClient();
        (await PostLoginAsync(otherBrowser, email, Password)).StatusCode.Should().Be(HttpStatusCode.Redirect);

        TestLog.Act("the password is changed in one of them, then an app asks each for a sign-in");
        (await ChangePasswordAsync(thisBrowser, Password, NewPassword)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        var other = await otherBrowser.GetAsync(AuthorizationRequest(BffClient.User).Path);
        var mine = await thisBrowser.GetAsync(AuthorizationRequest(BffClient.User).Path);

        TestLog.Assert("the other browser is asked for the password; this one goes back to the app without it");
        other.Headers.Location!.AbsolutePath.Should().Be("/login");
        mine.Headers.Location!.ToString().Should().StartWith(BffClient.User.RedirectUri);
    }

    [Test]
    public async Task ChangingThePassword_ShouldRevokeTheTokensTheAppsHold()
    {
        TestLog.Arrange("a player signed in to the player app — the refresh token it holds");
        var client = CreateClient();
        var email = UniqueEmail("tokens");
        await RegisterAndConfirmAsync(client, email);
        var tokens = await CompleteAuthorizationCodeFlowAsync(client, email);

        TestLog.Act("the password is changed");
        (await ChangePasswordAsync(client, Password, NewPassword)).StatusCode.Should().Be(HttpStatusCode.Redirect);

        TestLog.Assert("the refresh token issued before it is refused");
        var refreshed = await RefreshAsync(CreateClient(), tokens.refresh_token!);
        refreshed.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await refreshed.Content.ReadFromJsonAsync<TokenErrorResponse>())!.error.Should().Be("invalid_grant");
    }

    private static IEnumerable<TestCaseData> Refusals() =>
    [
        new TestCaseData("not-the-current-one", NewPassword, DomainErrors.Account.CurrentPasswordWrong().Message)
            .SetName("AWrongCurrentPassword_ShouldBeRefused_AndChangeNothing"),
        new TestCaseData(Password, Password, DomainErrors.Account.PasswordUnchangedMessage)
            .SetName("TheCurrentPasswordAgain_ShouldBeRefused_AndChangeNothing"),
        new TestCaseData(Password, "qwerty-qwerty-qwerty", DomainErrors.Account.PasswordObviousMessage)
            .SetName("AnObviousNewPassword_ShouldBeRefused_AndChangeNothing"),
        new TestCaseData(Password, "my-{nickname}-pass", DomainErrors.Account.PasswordHoldsNameMessage)
            .SetName("ANewPasswordHoldingTheNickname_ShouldBeRefused_AndChangeNothing")
    ];

    [TestCaseSource(nameof(Refusals))]
    public async Task ARefusedChange_ShouldSayWhy_AndChangeNothing(string currentPassword, string newPassword, string why)
    {
        TestLog.Arrange("a player signed in here");
        var (client, email, accountId, nickname) = await SignedInAsync("refused");

        TestLog.Act("the change is submitted");
        var response = await ChangePasswordAsync(client, currentPassword, newPassword.Replace("{nickname}", nickname, StringComparison.Ordinal));

        TestLog.Assert("the page says why; the password stays, and nothing is published");
        var page = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest, page);
        page.Should().Contain(why);
        (await PostLoginAsync(CreateClient(), email, Password)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        (await OutboxEventsAsync<AccountCredentialsChangedEvent>()).Should().NotContain(e => e.AccountId == accountId);
    }

    [Test]
    public async Task ThePage_WithoutASignInHere_ShouldLeadToTheSignIn_AndBackAfterIt()
    {
        TestLog.Arrange("a confirmed player not signed in here, and the token an app holds for the player");
        var client = CreateClient();
        var email = UniqueEmail("not-signed-in");
        await RegisterAndConfirmAsync(client, email);
        var token = (await CompleteAuthorizationCodeFlowAsync(CreateClient(), email)).access_token;

        TestLog.Act("the page is opened without a sign-in here — and with the app's token");
        var page = await client.GetAsync(PasswordPage);
        var withAToken = await CreateClient().SendAsync(Bearer(HttpMethod.Get, PasswordPage, token));

        TestLog.Assert("both are led to the sign-in, which returns to the page");
        page.StatusCode.Should().Be(HttpStatusCode.Redirect);
        page.Headers.Location!.PathAndQuery.Should().Be($"/login?returnUrl={Uri.EscapeDataString(PasswordPage)}");
        withAToken.Headers.Location!.AbsolutePath.Should().Be("/login", "an app's token does not open an account page");
        var signedIn = await PostLoginAsync(client, email, Password, returnUrl: PasswordPage);
        signedIn.Headers.Location!.OriginalString.Should().Be(PasswordPage);
    }

    [Test]
    public async Task ThePage_ShouldOfferARandomPassword_AndTellTheBrowserTheRule()
    {
        var (client, _, _, _) = await SignedInAsync("page");

        var page = await client.GetStringAsync(PasswordPage);

        page.Should().Contain("<button type=\"button\" data-generates=\"new-password\" hidden>")
            .And.Contain("<script src=\"/account.js\" defer></script>");
        InputOf(page, "current-password").Should().Contain("autocomplete=\"current-password\"");
        InputOf(page, "new-password").Should()
            .Contain($"minlength=\"{Passwords.MinLength}\"").And.Contain($"maxlength=\"{Passwords.MaxLength}\"")
            .And.Contain("autocomplete=\"new-password\"");
    }

    /// <summary>A confirmed player signed in here: the browser, the e-mail address, the account's id and its nickname.</summary>
    private async Task<(HttpClient Client, string Email, Guid AccountId, string Nickname)> SignedInAsync(string prefix)
    {
        var client = CreateClient();
        var email = UniqueEmail(prefix);
        var nickname = UniqueNickname(prefix);
        var accountId = await RegisterAndConfirmAsync(client, email, nickname: nickname);
        (await PostLoginAsync(client, email, Password)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        return (client, email, accountId, nickname);
    }
}
