using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;
using Platform.Shared.Testing;
using TurnBasedGame.Contracts.IdentityService;
using TurnBasedGame.IdentityService.Application.Auth;
using TurnBasedGame.IdentityService.Domain.Entities;
using TurnBasedGame.IdentityService.Domain.Errors;
using TurnBasedGame.IdentityService.Infrastructure.Auth;
using TurnBasedGame.IdentityService.Infrastructure.Data;
using TurnBasedGame.IdentityService.Infrastructure.Messaging;

namespace TurnBasedGame.IdentityService.Integration.Tests;

/// <summary>
/// A forgotten password reset by an emailed link: "forgot your password" answers the same whatever the address, and an
/// account gets the link, one email per cooldown — an unconfirmed one too, which the reset confirms (an address someone
/// registered before its owner passes to the owner); the link lives its lifetime and works once; the new password
/// keeps the password rule and differs from the current one; the reset ends whatever the account was signed in with, lifts
/// a lockout and tells the account by email. A wrong link says nothing of the account behind it.
/// </summary>
[TestFixture]
public sealed class PasswordResetTests : IdentityIntegrationTestBase
{
    private const string NewPassword = "another-test-passphrase";
    private const string ReturnUrl = "/connect/authorize?client_id=user-bff&scope=openid";

    /// <summary>The service's clock: a test moves it past the email's cooldown instead of waiting.</summary>
    private readonly FakeTimeProvider _clock = new(DateTimeOffset.UtcNow);

    private readonly AccountWritesAtOnce _writesAtOnce = new();

    protected override void ConfigureTestServices(IServiceCollection services)
    {
        services.AddSingleton<TimeProvider>(_clock);
        services.ConfigureDbContext<IdentityDbContext>(options => options.AddInterceptors(_writesAtOnce));
    }

    [Test]
    public async Task TheLinkPostedTwiceAtOnce_ShouldSetThePasswordOnce_TheOtherToldItDoesNotWork()
    {
        TestLog.Arrange("a confirmed player's reset link");
        var email = UniqueEmail("reset-twice");
        await RegisterAndConfirmAsync(CreateClient(), email);
        (await ForgotPasswordAsync(CreateClient(), email)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        var link = (await QueuedPasswordResetsAsync(email)).Single().Link;
        var query = System.Web.HttpUtility.ParseQueryString(new Uri(new Uri(Origin), link).Query);

        TestLog.Act("its button pressed twice: both posts past the link's checks before either writes");
        _writesAtOnce.Arm();
        var answers = await SubmitFormTwiceAtOnceAsync(CreateClient(), link, "/reset-password",
            ("userId", query["userId"]), ("token", query["token"]), ("returnUrl", query["returnUrl"]), ("newPassword", NewPassword));

        TestLog.Assert("one set the password; the other is the page of a link that does not work");
        await ShouldBeOneDoneTheOtherSpentAsync(answers);
        (await PostLoginAsync(CreateClient(), email, NewPassword)).StatusCode.Should().Be(HttpStatusCode.Redirect);
    }

    [Test]
    public async Task ForgotPassword_ShouldEmailALink_ToAnAccount_AnsweringTheSameWhateverTheAddress()
    {
        TestLog.Arrange("a confirmed account, an unconfirmed one and an address of no account");
        var confirmed = UniqueEmail("forgot-confirmed");
        await RegisterAndConfirmAsync(CreateClient(), confirmed);
        var unconfirmed = UniqueEmail("forgot-unconfirmed");
        (await RegisterAsync(CreateClient(), unconfirmed)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        var unknown = UniqueEmail("forgot-unknown");

        TestLog.Act("each asks for a reset");
        var answers = new List<string>();
        foreach (var email in new[] { confirmed, unconfirmed, unknown })
        {
            var response = await ForgotPasswordAsync(CreateClient(), email);
            response.StatusCode.Should().Be(HttpStatusCode.Redirect);
            answers.Add(response.Headers.Location!.OriginalString);
        }

        TestLog.Assert("one answer for all three; a link to each account, none to an address of no account");
        answers.Should().AllBe("/forgot-password/sent");
        (await QueuedPasswordResetsAsync(confirmed)).Should().ContainSingle();
        (await QueuedPasswordResetsAsync(unconfirmed)).Should().ContainSingle();
        (await QueuedPasswordResetsAsync(unknown)).Should().BeEmpty();
    }

    [Test]
    public async Task AnAddressRegisteredBeforeItsOwner_ShouldPassToTheOwner_ByAReset()
    {
        TestLog.Arrange("an address someone registered without its mailbox, never confirmed");
        var email = UniqueEmail("reset-squatted");
        (await RegisterAsync(CreateClient(), email)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        (await PostLoginAsync(CreateClient(), email, Password)).StatusCode.Should().Be(HttpStatusCode.BadRequest,
            "an unconfirmed account does not sign in");

        TestLog.Act("the mailbox's owner resets the password by the emailed link");
        (await ForgotPasswordAsync(CreateClient(), email)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        var link = (await QueuedPasswordResetsAsync(email)).Single().Link;
        var reset = await ResetPasswordAsync(CreateClient(), link, NewPassword);

        TestLog.Assert("the address is confirmed: the owner's password signs in, the first one no longer");
        reset.StatusCode.Should().Be(HttpStatusCode.Redirect, await reset.Content.ReadAsStringAsync());
        (await PostLoginAsync(CreateClient(), email, NewPassword)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        (await PostLoginAsync(CreateClient(), email, Password)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Test]
    public async Task TheLink_ShouldSetANewPassword_LeadOnToTheSignIn_AndWorkOnce()
    {
        TestLog.Arrange("a confirmed player who forgot the password on the way to an app's sign-in");
        var email = UniqueEmail("reset");
        await RegisterAndConfirmAsync(CreateClient(), email);
        (await ForgotPasswordAsync(CreateClient(), email, ReturnUrl)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        var link = (await QueuedPasswordResetsAsync(email)).Single().Link;

        TestLog.Act("the link opened in a browser, a new password set");
        var browser = CreateClient();
        var reset = await ResetPasswordAsync(browser, link, NewPassword);

        TestLog.Assert("on to the sign-in, the return address kept; the new password signs in, the old one no longer");
        reset.StatusCode.Should().Be(HttpStatusCode.Redirect, await reset.Content.ReadAsStringAsync());
        reset.Headers.Location!.OriginalString.Should().Be($"/login?reset=true&returnUrl={Uri.EscapeDataString(ReturnUrl)}");
        (await browser.GetStringAsync(reset.Headers.Location)).Should().Contain("Your password is reset.");
        (await PostLoginAsync(CreateClient(), email, Password)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await PostLoginAsync(CreateClient(), email, NewPassword)).StatusCode.Should().Be(HttpStatusCode.Redirect);

        TestLog.Assert("the link no longer opens");
        var again = await CreateClient().GetAsync(link);
        again.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await again.Content.ReadAsStringAsync()).Should().Contain("This link does not work");
    }

    [Test]
    public async Task AReset_ShouldEndWhateverTheAccountWasSignedInWith_AndTellTheAccount()
    {
        TestLog.Arrange("a player signed in here and in the player app — its refresh token");
        var signedIn = CreateClient();
        var email = UniqueEmail("reset-ends");
        var accountId = await RegisterAndConfirmAsync(signedIn, email);
        var tokens = await CompleteAuthorizationCodeFlowAsync(signedIn, email);

        TestLog.Act("the password is reset by the emailed link, in another browser");
        (await ForgotPasswordAsync(CreateClient(), email)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        var link = (await QueuedPasswordResetsAsync(email)).Single().Link;
        (await ResetPasswordAsync(CreateClient(), link, NewPassword)).StatusCode.Should().Be(HttpStatusCode.Redirect);

        TestLog.Assert("the sign-in here asks for the password, the refresh token is refused, the change is published");
        (await signedIn.GetAsync(AuthorizationRequest(BffClient.User).Path)).Headers.Location!.AbsolutePath.Should().Be("/login");
        var refreshed = await RefreshAsync(CreateClient(), tokens.refresh_token!);
        (await refreshed.Content.ReadFromJsonAsync<TokenErrorResponse>())!.error.Should().Be("invalid_grant");
        (await OutboxEventsAsync<AccountCredentialsChangedEvent>()).Should().ContainSingle(e => e.AccountId == accountId);

        TestLog.Assert("and the account is told by email");
        (await OutboxEventsAsync<PasswordResetNoticeRequestedEvent>()).Should()
            .ContainSingle(e => e.UserId == accountId && e.Email == email);
    }

    private static IEnumerable<TestCaseData> Refusals() =>
    [
        new TestCaseData(Password, DomainErrors.Account.PasswordUnchangedMessage)
            .SetName("TheCurrentPasswordAgain_ShouldBeRefused_AndChangeNothing"),
        new TestCaseData("qwerty-qwerty-qwerty", DomainErrors.Account.PasswordObviousMessage)
            .SetName("AnObviousNewPassword_ShouldBeRefused_AndChangeNothing"),
        new TestCaseData("my-{nickname}-pass", DomainErrors.Account.PasswordHoldsNameMessage)
            .SetName("ANewPasswordHoldingTheNickname_ShouldBeRefused_AndChangeNothing")
    ];

    [TestCaseSource(nameof(Refusals))]
    public async Task ARefusedReset_ShouldSayWhy_AndChangeNothing(string newPassword, string why)
    {
        TestLog.Arrange("a confirmed player's reset link");
        var email = UniqueEmail("reset-refused");
        var nickname = UniqueNickname("reset-refused");
        var accountId = await RegisterAndConfirmAsync(CreateClient(), email, nickname: nickname);
        (await ForgotPasswordAsync(CreateClient(), email)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        var link = (await QueuedPasswordResetsAsync(email)).Single().Link;

        TestLog.Act("the new password is submitted");
        var response = await ResetPasswordAsync(CreateClient(), link, newPassword.Replace("{nickname}", nickname, StringComparison.Ordinal));

        TestLog.Assert("the page says why; the password stays, nothing is published, and the link still works");
        var page = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest, page);
        page.Should().Contain(why);
        (await PostLoginAsync(CreateClient(), email, Password)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        (await OutboxEventsAsync<AccountCredentialsChangedEvent>()).Should().NotContain(e => e.AccountId == accountId);
        (await ResetPasswordAsync(CreateClient(), link, NewPassword)).StatusCode.Should().Be(HttpStatusCode.Redirect);
    }

    [Test]
    public async Task AWrongLink_ShouldSayNothingOfTheAccount()
    {
        TestLog.Arrange("a confirmed account, and a forged link to it");
        var nickname = UniqueNickname("forged");
        var accountId = await RegisterAndConfirmAsync(CreateClient(), UniqueEmail("forged"), nickname: nickname);
        var forged = $"/reset-password?userId={accountId}&token=forged";

        TestLog.Act("the forged link is opened, and its form posted with a password holding the nickname");
        var opened = await CreateClient().GetAsync(forged);
        var client = CreateClient();
        var posted = await SubmitFormAsync(client, "/forgot-password", "/reset-password",
            ("userId", accountId.ToString()), ("token", "forged"), ("newPassword", $"my-{nickname}-pass"));

        TestLog.Assert("both say only that the link does not work — not what the password should not hold");
        opened.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await opened.Content.ReadAsStringAsync()).Should().Contain("This link does not work");
        var page = await posted.Content.ReadAsStringAsync();
        posted.StatusCode.Should().Be(HttpStatusCode.BadRequest, page);
        page.Should().Contain("This link does not work").And.NotContain(DomainErrors.Account.PasswordHoldsNameMessage);
    }

    [Test]
    public async Task ForgotPassword_WithinTheCooldown_ShouldSendNothing_AndKeepTheLinkAlive()
    {
        TestLog.Arrange("a confirmed account that asked for a reset");
        var email = UniqueEmail("reset-cooldown");
        await RegisterAndConfirmAsync(CreateClient(), email);
        (await ForgotPasswordAsync(CreateClient(), email)).StatusCode.Should().Be(HttpStatusCode.Redirect);

        TestLog.Act("it asks again at once, then once the cooldown is over");
        (await ForgotPasswordAsync(CreateClient(), email)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        var withinTheCooldown = (await QueuedPasswordResetsAsync(email)).Count;
        _clock.Advance(Factory.Services.GetRequiredService<IOptions<AuthOptions>>().Value.PasswordResetEmailCooldown + TimeSpan.FromSeconds(1));
        (await ForgotPasswordAsync(CreateClient(), email)).StatusCode.Should().Be(HttpStatusCode.Redirect);

        TestLog.Assert("one email within the cooldown, a second after it — and the first link still works");
        withinTheCooldown.Should().Be(1);
        var links = await QueuedPasswordResetsAsync(email);
        links.Should().HaveCount(2);
        (await CreateClient().GetAsync(links[0].Link)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Test]
    public async Task AReset_ShouldLiftEveryLockOfTheAccount()
    {
        TestLog.Arrange("an account locked by wrong passwords from two networks");
        var email = UniqueEmail("reset-locked");
        await RegisterAndConfirmAsync(CreateClient(), email);
        var networks = new[] { "198.51.100.1", "198.51.100.2" };
        foreach (var network in networks)
        {
            for (var attempt = 0; attempt < 5; attempt++)
            {
                (await PostLoginAsync(CreateClient(network), email, "WrongPassword")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
            }
        }

        TestLog.Act("its owner resets the password by the emailed link");
        (await ForgotPasswordAsync(CreateClient(), email)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        var link = (await QueuedPasswordResetsAsync(email)).Single().Link;
        (await ResetPasswordAsync(CreateClient(), link, NewPassword)).StatusCode.Should().Be(HttpStatusCode.Redirect);

        TestLog.Assert("the new password signs in at once from both: owning the mailbox proved the account");
        foreach (var network in networks)
        {
            (await PostLoginAsync(CreateClient(network), email, NewPassword)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        }
    }

    [Test]
    public async Task TheLink_ShouldLiveTheResetsOwnLifetime()
    {
        TestLog.Arrange("the reset's token provider, and a service whose links live one tick");
        using var scope = Factory.Services.CreateScope();
        var lifetime = scope.ServiceProvider.GetRequiredService<IOptions<AuthOptions>>().Value.PasswordResetTokenLifetime;
        scope.ServiceProvider.GetRequiredService<IOptions<IdentityOptions>>().Value.Tokens.PasswordResetTokenProvider
            .Should().Be(PasswordResetTokenProvider.ProviderName);
        scope.ServiceProvider.GetRequiredService<IOptions<PasswordResetTokenProviderOptions>>().Value.TokenLifespan
            .Should().Be(lifetime).And.Be(TimeSpan.FromHours(1));
        await using var oneTick = Factory.WithWebHostBuilder(builder => builder.UseSetting("Auth:PasswordResetTokenLifetime", "00:00:00.0000001"));
        var client = oneTick.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = true });
        var email = UniqueEmail("reset-expired");
        await RegisterAndConfirmAsync(client, email);

        TestLog.Act("a link is asked for and opened");
        (await ForgotPasswordAsync(client, email)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        var opened = await client.GetAsync((await QueuedPasswordResetsAsync(email)).Single().Link);

        TestLog.Assert("it has expired");
        opened.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await opened.Content.ReadAsStringAsync()).Should().Contain("This link does not work");
    }

    [TestCase("Auth:PasswordResetTokenLifetime")]
    [TestCase("Auth:PasswordResetEmailCooldown")]
    public void AResetSettingOfNoLength_ShouldStopTheStart_NamingItsKey(string key)
    {
        using var service = Factory.WithWebHostBuilder(builder => builder.UseSetting(key, "00:00:00"));

        var start = () => service.Server;

        start.Should().Throw<Exception>().Where(failure => failure.ToString().Contains($"{key} must be positive"));
    }

    [Test]
    public async Task TheResetPage_ShouldOfferARandomPassword_AndTellTheBrowserTheRule()
    {
        var email = UniqueEmail("reset-page");
        await RegisterAndConfirmAsync(CreateClient(), email);
        (await ForgotPasswordAsync(CreateClient(), email)).StatusCode.Should().Be(HttpStatusCode.Redirect);

        var page = await CreateClient().GetStringAsync((await QueuedPasswordResetsAsync(email)).Single().Link);

        page.Should().Contain("<button type=\"button\" data-generates=\"new-password\" hidden>")
            .And.Contain("<script src=\"/account.js\" defer></script>");
        InputOf(page, "new-password").Should()
            .Contain($"minlength=\"{Passwords.MinLength}\"").And.Contain($"maxlength=\"{Passwords.MaxLength}\"")
            .And.Contain("autocomplete=\"new-password\"");
    }

    [Test]
    public async Task TheSignInPage_ShouldOfferAReset_CarryingItsReturnAddress()
    {
        var page = await CreateClient().GetStringAsync($"/login?returnUrl={Uri.EscapeDataString(ReturnUrl)}");

        page.Should().Contain($"href=\"/forgot-password?returnUrl={Uri.EscapeDataString(ReturnUrl)}\"");
    }
}
