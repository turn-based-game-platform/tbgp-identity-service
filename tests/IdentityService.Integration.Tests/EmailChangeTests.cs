using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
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
using TurnBasedGame.IdentityService.Infrastructure.Data;
using TurnBasedGame.IdentityService.Infrastructure.Messaging;

namespace TurnBasedGame.IdentityService.Integration.Tests;

/// <summary>
/// An e-mail address changed on this service's page, signed in here: the current password is asked, and a link goes to the
/// new address, which changes only when the link is followed — signed in to the same account, by the page's button. An
/// address another account holds is answered as a free one and gets no link (its holder is told someone tried —
/// <see cref="AddressAttemptTests"/>); one link per account within the cooldown.
/// The change ends whatever the account was signed in with elsewhere, keeps this browser's sign-in and tells the previous
/// address, the new one masked.
/// </summary>
[TestFixture]
public sealed class EmailChangeTests : IdentityIntegrationTestBase
{
    private const string EmailPage = "/account/email";

    /// <summary>The service's clock: a test moves it past the email's cooldown instead of waiting.</summary>
    private readonly FakeTimeProvider _clock = new(DateTimeOffset.UtcNow);

    private readonly AccountWritesAtOnce _writesAtOnce = new();

    protected override void ConfigureTestServices(IServiceCollection services)
    {
        services.AddSingleton<TimeProvider>(_clock);
        services.ConfigureDbContext<IdentityDbContext>(options => options.AddInterceptors(_writesAtOnce));
    }

    [Test]
    public async Task TheLinkPostedTwiceAtOnce_ShouldChangeTheAddressOnce_TheOtherToldItDoesNotWork()
    {
        TestLog.Arrange("a player's link to a new address");
        var (client, _, _) = await SignedInAsync("twice");
        var newEmail = UniqueEmail("twice-new");
        (await ChangeEmailAsync(client, newEmail)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        var link = (await QueuedEmailChangesAsync(newEmail)).Single();
        var query = System.Web.HttpUtility.ParseQueryString(new Uri(new Uri(Origin), link).Query);

        TestLog.Act("its button pressed twice: both posts past the link's checks before either writes");
        _writesAtOnce.Arm();
        var answers = await SubmitFormTwiceAtOnceAsync(
            client, link, "/account/email/confirm", ("email", query["email"]), ("token", query["token"]));

        TestLog.Assert("one changed the address; the other is the page of a link that does not work");
        await ShouldBeOneDoneTheOtherSpentAsync(answers);
    }

    [Test]
    public async Task TheLinkSentToTheNewAddress_ShouldChangeIt_AndTheAccountSignsInWithItFromThenOn()
    {
        TestLog.Arrange("a player signed in here");
        var (client, email, _) = await SignedInAsync("changes");
        var newEmail = UniqueEmail("changed");

        TestLog.Act("the player asks for the new address");
        var asked = await ChangeEmailAsync(client, newEmail);

        TestLog.Assert("the page says a link went to the new address; until it is followed, nothing changes");
        asked.StatusCode.Should().Be(HttpStatusCode.Redirect, await asked.Content.ReadAsStringAsync());
        asked.Headers.Location!.OriginalString.Should().Be($"{EmailPage}?sent=true");
        (await client.GetStringAsync(asked.Headers.Location)).Should().Contain("We sent a link to the new address.");
        var link = (await QueuedEmailChangesAsync(newEmail)).Should().ContainSingle().Subject;
        (await PostLoginAsync(CreateClient(), email, Password)).StatusCode.Should().Be(HttpStatusCode.Redirect);

        TestLog.Act("the link is followed in the same browser, and its button pressed");
        var changed = await ConfirmEmailChangeAsync(client, link);

        TestLog.Assert("the page says so; the new address signs in, the old one no longer");
        changed.StatusCode.Should().Be(HttpStatusCode.Redirect, await changed.Content.ReadAsStringAsync());
        changed.Headers.Location!.OriginalString.Should().Be($"{EmailPage}?changed=true");
        (await client.GetStringAsync(changed.Headers.Location))
            .Should().Contain("Your email address is changed").And.Contain(newEmail);
        (await PostLoginAsync(CreateClient(), newEmail, Password)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        (await PostLoginAsync(CreateClient(), email, Password)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Test]
    public async Task OpeningTheLink_ShouldOnlyAsk_TheButtonChangesTheAddress()
    {
        TestLog.Arrange("a player who asked for a new address");
        var (client, email, _) = await SignedInAsync("opens");
        var newEmail = UniqueEmail("opened");
        (await ChangeEmailAsync(client, newEmail)).StatusCode.Should().Be(HttpStatusCode.Redirect);

        TestLog.Act("the link is opened — as a mail scanner would, and the player who does not press the button");
        var opened = await client.GetAsync((await QueuedEmailChangesAsync(newEmail)).Single());

        TestLog.Assert("the page names the new address and asks; the address stays");
        var page = await opened.Content.ReadAsStringAsync();
        opened.StatusCode.Should().Be(HttpStatusCode.OK, page);
        page.Should().Contain(newEmail).And.Contain("Change the address");
        (await PostLoginAsync(CreateClient(), email, Password)).StatusCode.Should().Be(HttpStatusCode.Redirect);
    }

    [Test]
    public async Task AChange_ShouldEndWhateverTheAccountWasSignedInWith_KeepThisBrowser_AndTellThePreviousAddress()
    {
        TestLog.Arrange("a player signed in to the player app in one browser and here in another");
        var thisBrowser = CreateClient();
        var email = UniqueEmail("ends");
        var accountId = await RegisterAndConfirmAsync(thisBrowser, email, nickname: UniqueNickname("ends"));
        var otherBrowser = CreateClient();
        var tokens = await CompleteAuthorizationCodeFlowAsync(otherBrowser, email);
        (await PostLoginAsync(thisBrowser, email, Password)).StatusCode.Should().Be(HttpStatusCode.Redirect);

        TestLog.Act("the address is changed in this browser");
        var newEmail = UniqueEmail("ended");
        (await ChangeEmailAsync(thisBrowser, newEmail)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        (await ConfirmEmailChangeAsync(thisBrowser, (await QueuedEmailChangesAsync(newEmail)).Single()))
            .StatusCode.Should().Be(HttpStatusCode.Redirect);

        TestLog.Assert("the other browser is asked for the password, this one goes to the app without it");
        (await otherBrowser.GetAsync(AuthorizationRequest(BffClient.User).Path)).Headers.Location!.AbsolutePath.Should().Be("/login");
        (await thisBrowser.GetAsync(AuthorizationRequest(BffClient.User).Path))
            .Headers.Location!.ToString().Should().StartWith(BffClient.User.RedirectUri);

        TestLog.Assert("the refresh token is refused, the change is published, the previous address is told — masked");
        var refreshed = await RefreshAsync(CreateClient(), tokens.refresh_token!);
        (await refreshed.Content.ReadFromJsonAsync<TokenErrorResponse>())!.error.Should().Be("invalid_grant");
        (await OutboxEventsAsync<AccountCredentialsChangedEvent>()).Should().ContainSingle(e => e.AccountId == accountId);
        (await OutboxEventsAsync<EmailChangeNoticeRequestedEvent>()).Should()
            .ContainSingle(e => e.UserId == accountId)
            .Which.Should().Match<EmailChangeNoticeRequestedEvent>(e => e.Email == email && e.MaskedNewEmail == EmailAddresses.Masked(newEmail));
    }

    [Test]
    public async Task AnAddressAnotherAccountHolds_ShouldBeAnsweredAsAFreeOne_AndGetNoLink()
    {
        TestLog.Arrange("a player signed in here, and another account's address");
        var (client, _, _) = await SignedInAsync("taker");
        var taken = UniqueEmail("taken");
        await RegisterAndConfirmAsync(CreateClient(), taken);

        TestLog.Act("the player asks for that address, then for a free one at once");
        var asked = await ChangeEmailAsync(client, taken);
        var again = await ChangeEmailAsync(client, UniqueEmail("free"));

        TestLog.Assert("the same answer as a free address — and its cooldown: nothing tells the address is taken");
        asked.StatusCode.Should().Be(HttpStatusCode.Redirect);
        asked.Headers.Location!.OriginalString.Should().Be($"{EmailPage}?sent=true");
        (await QueuedEmailChangesAsync(taken)).Should().BeEmpty();
        again.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await again.Content.ReadAsStringAsync()).Should().Contain("A link to confirm a new address was sent less than 30 minutes ago");
    }

    private static IEnumerable<TestCaseData> Refusals() =>
    [
        new TestCaseData("{new}", "not-the-current-one", DomainErrors.Account.CurrentPasswordWrong().Message)
            .SetName("AWrongCurrentPassword_ShouldBeRefused_AndSendNothing"),
        new TestCaseData("{current}", Password, DomainErrors.Account.EmailUnchangedMessage)
            .SetName("TheCurrentAddress_ShouldBeRefused_AndSendNothing"),
        new TestCaseData("{CURRENT}", Password, DomainErrors.Account.EmailUnchangedMessage)
            .SetName("TheCurrentAddressInOtherCase_ShouldBeRefused_AndSendNothing"),
        new TestCaseData("not-an-address", Password, "is not a valid email address")
            .SetName("NotAnAddress_ShouldBeRefused_AndSendNothing")
    ];

    [TestCaseSource(nameof(Refusals))]
    public async Task ARefusedRequest_ShouldSayWhy_AndSendNothing(string newEmail, string currentPassword, string why)
    {
        TestLog.Arrange("a player signed in here");
        var (client, email, accountId) = await SignedInAsync("refused");
        var asked = newEmail
            .Replace("{new}", UniqueEmail("refused-new"), StringComparison.Ordinal)
            .Replace("{current}", email, StringComparison.Ordinal)
            .Replace("{CURRENT}", email.ToUpperInvariant(), StringComparison.Ordinal);

        TestLog.Act("the new address is asked");
        var response = await ChangeEmailAsync(client, asked, currentPassword);

        TestLog.Assert("the page says why, showing the address as it is; no link goes out");
        var page = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest, page);
        page.Should().Contain(why).And.Contain(email);
        (await OutboxEventsAsync<EmailChangeRequestedEvent>()).Should().NotContain(e => e.UserId == accountId);
    }

    [Test]
    public async Task WithinTheCooldown_ShouldSendNothing_AndSaySo_ThenTheFirstLinkStillWorks()
    {
        TestLog.Arrange("a player who asked for a new address");
        var (client, email, _) = await SignedInAsync("cooldown");
        var first = UniqueEmail("cooldown-first");
        (await ChangeEmailAsync(client, first)).StatusCode.Should().Be(HttpStatusCode.Redirect);

        TestLog.Act("another address at once, then once the cooldown is over — signed in again, as the sign-in lapsed too");
        var withinTheCooldown = await ChangeEmailAsync(client, UniqueEmail("cooldown-second"));
        _clock.Advance(Factory.Services.GetRequiredService<IOptions<AuthOptions>>().Value.EmailChangeEmailCooldown + TimeSpan.FromSeconds(1));
        (await PostLoginAsync(client, email, Password)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        var second = UniqueEmail("cooldown-third");
        var afterIt = await ChangeEmailAsync(client, second);

        TestLog.Assert("refused within it, saying so; sent after it; the first link still changes the address");
        withinTheCooldown.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await withinTheCooldown.Content.ReadAsStringAsync()).Should().Contain("ask for another once they have passed");
        afterIt.StatusCode.Should().Be(HttpStatusCode.Redirect);
        (await QueuedEmailChangesAsync(second)).Should().ContainSingle();
        (await ConfirmEmailChangeAsync(client, (await QueuedEmailChangesAsync(first)).Single()))
            .StatusCode.Should().Be(HttpStatusCode.Redirect);
    }

    [Test]
    public async Task TheLink_ShouldWorkOnlySignedInToItsAccount()
    {
        TestLog.Arrange("a player's link to a new address, a browser not signed in and a browser of another account");
        var (client, email, _) = await SignedInAsync("own-link");
        var newEmail = UniqueEmail("own-link-new");
        (await ChangeEmailAsync(client, newEmail)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        var link = (await QueuedEmailChangesAsync(newEmail)).Single();
        var (stranger, _, _) = await SignedInAsync("stranger");

        TestLog.Act("each opens the link");
        var notSignedIn = CreateClient();
        var anonymous = await notSignedIn.GetAsync(link);
        var anotherAccount = await stranger.GetAsync(link);

        TestLog.Assert("without a sign-in — to the sign-in, which returns to the link; another account's — it does not work");
        anonymous.StatusCode.Should().Be(HttpStatusCode.Redirect);
        var signIn = new Uri(new Uri("http://localhost"), anonymous.Headers.Location!);
        signIn.AbsolutePath.Should().Be("/login");
        System.Web.HttpUtility.ParseQueryString(signIn.Query)["returnUrl"].Should().Be(link);
        (await PostLoginAsync(notSignedIn, email, Password, returnUrl: link)).Headers.Location!.OriginalString.Should().Be(link);
        anotherAccount.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await anotherAccount.Content.ReadAsStringAsync()).Should().Contain("This link does not work");
    }

    [Test]
    public async Task TheLink_ShouldWorkOnce()
    {
        TestLog.Arrange("a player whose address was changed by the link");
        var (client, _, _) = await SignedInAsync("once");
        var newEmail = UniqueEmail("once-new");
        (await ChangeEmailAsync(client, newEmail)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        var link = (await QueuedEmailChangesAsync(newEmail)).Single();
        (await ConfirmEmailChangeAsync(client, link)).StatusCode.Should().Be(HttpStatusCode.Redirect);

        TestLog.Act("the link is opened again");
        var again = await client.GetAsync(link);

        TestLog.Assert("it does not work");
        again.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await again.Content.ReadAsStringAsync()).Should().Contain("This link does not work");
    }

    [Test]
    public async Task ALinkToAnAddressTakenSinceItWasSent_ShouldNotWork_AndChangeNothing()
    {
        TestLog.Arrange("a player's link to a new address, which another account registers meanwhile");
        var (client, email, _) = await SignedInAsync("raced");
        var newEmail = UniqueEmail("raced-new");
        (await ChangeEmailAsync(client, newEmail)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        var link = (await QueuedEmailChangesAsync(newEmail)).Single();
        (await RegisterAsync(CreateClient(), newEmail)).StatusCode.Should().Be(HttpStatusCode.Redirect);

        TestLog.Act("the link's button is pressed");
        var changed = await ConfirmEmailChangeAsync(client, link);

        TestLog.Assert("the link does not work, and the account keeps its address whole — it still signs in with it");
        changed.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await changed.Content.ReadAsStringAsync()).Should().Contain("This link does not work");
        (await client.GetStringAsync(EmailPage)).Should().Contain(email);
        (await PostLoginAsync(CreateClient(), email, Password)).StatusCode.Should().Be(HttpStatusCode.Redirect);
    }

    [Test]
    public async Task TheLink_ShouldLiveTheConfirmationLinksLifetime()
    {
        TestLog.Arrange("a player, and a service whose links confirming an address live one tick");
        var email = UniqueEmail("expires");
        await RegisterAndConfirmAsync(CreateClient(), email);
        await using var oneTick = Factory.WithWebHostBuilder(builder => builder.UseSetting("Auth:EmailConfirmationTokenLifetime", "00:00:00.0000001"));
        var client = oneTick.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = true });
        (await PostLoginAsync(client, email, Password)).StatusCode.Should().Be(HttpStatusCode.Redirect);

        TestLog.Act("a link is asked for and opened");
        var newEmail = UniqueEmail("expired");
        (await ChangeEmailAsync(client, newEmail)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        var opened = await client.GetAsync((await QueuedEmailChangesAsync(newEmail)).Single());

        TestLog.Assert("it has expired");
        opened.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await opened.Content.ReadAsStringAsync()).Should().Contain("This link does not work");
    }

    [Test]
    public void ACooldownOfNoLength_ShouldStopTheStart_NamingItsKey()
    {
        using var service = Factory.WithWebHostBuilder(builder => builder.UseSetting("Auth:EmailChangeEmailCooldown", "00:00:00"));

        var start = () => service.Server;

        start.Should().Throw<Exception>().Where(failure => failure.ToString().Contains("Auth:EmailChangeEmailCooldown must be positive"));
    }

    [Test]
    public async Task ThePage_ShouldShowTheAddress_AndTellTheBrowserWhatItAsks()
    {
        var (client, email, _) = await SignedInAsync("page");

        var page = await client.GetStringAsync(EmailPage);

        page.Should().Contain(email);
        InputOf(page, "new-email").Should().Contain("type=\"email\"")
            .And.Contain($"maxlength=\"{EmailAddresses.MaxLength}\"").And.Contain("autocomplete=\"email\"");
        InputOf(page, "current-password").Should().Contain("autocomplete=\"current-password\"");
    }

    /// <summary>A confirmed player signed in here: the browser, the e-mail address and the account's id.</summary>
    private async Task<(HttpClient Client, string Email, Guid AccountId)> SignedInAsync(string prefix)
    {
        var client = CreateClient();
        var email = UniqueEmail(prefix);
        var accountId = await RegisterAndConfirmAsync(client, email);
        (await PostLoginAsync(client, email, Password)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        return (client, email, accountId);
    }
}
