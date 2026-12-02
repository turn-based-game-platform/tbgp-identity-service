using System.Net;
using System.Security.Cryptography;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;
using Platform.Shared.Testing;
using TurnBasedGame.IdentityService.Application.Auth;
using TurnBasedGame.IdentityService.Domain.Entities;
using TurnBasedGame.IdentityService.Domain.Errors;
using TurnBasedGame.IdentityService.Infrastructure.Data;

namespace TurnBasedGame.IdentityService.Integration.Tests;

/// <summary>
/// The account pages of this service, over HTTP as a browser uses them: registration → "check your email" → the
/// link in the email (a GET) → sign-in, with the return address carried all the way; sending the email again
/// (the earlier links die, one email per cooldown, the same answer for any address); and the two rules every page
/// keeps — a return address is followed only when it is a local path, and nothing a request carries reaches the
/// markup unencoded.
/// </summary>
[TestFixture]
public sealed class AccountPagesTests : IdentityIntegrationTestBase
{
    /// <summary>What the sign-in flow carries: the authorization request, a local path on this service.</summary>
    private const string AuthorizeReturnUrl = "/connect/authorize?client_id=user-bff&scope=openid";

    /// <summary>The service's clock: a test moves it past the email's cooldown instead of waiting.</summary>
    private readonly FakeTimeProvider _clock = new(DateTimeOffset.UtcNow);

    protected override void ConfigureTestServices(IServiceCollection services) => services.AddSingleton<TimeProvider>(_clock);

    // ── registration ─────────────────────────────────────────────────────────────────────────────

    [Test]
    public async Task Register_ShouldQueueTheConfirmationEmail_AndLeadToCheckYourEmail()
    {
        var client = CreateClient();
        var email = UniqueEmail("register");

        TestLog.Act("register through the page, on the way to the app's sign-in");
        var response = await RegisterAsync(client, email, returnUrl: AuthorizeReturnUrl);

        TestLog.Assert("on to \"check your email\", the return address kept");
        response.StatusCode.Should().Be(HttpStatusCode.Redirect, await response.Content.ReadAsStringAsync());
        response.Headers.Location!.OriginalString.Should().Be($"/register/sent?returnUrl={Uri.EscapeDataString(AuthorizeReturnUrl)}");

        TestLog.Assert("one email queued, its link carrying the return address");
        var email1 = (await QueuedConfirmationEmailsAsync(email)).Should().ContainSingle().Subject;
        email1.ReturnUrl.Should().Be(AuthorizeReturnUrl);
        email1.Link.Should().StartWith("/confirm-email?").And.EndWith($"&returnUrl={Uri.EscapeDataString(AuthorizeReturnUrl)}");
    }

    [Test]
    public async Task Register_WithoutTheAntiforgeryToken_ShouldBeRefused()
    {
        var email = UniqueEmail("no-antiforgery");

        var response = await CreateClient().PostAsync("/register", new FormUrlEncodedContent(
        [
            new KeyValuePair<string, string>("email", email),
            new KeyValuePair<string, string>("password", Password),
            new KeyValuePair<string, string>("nickname", "Forged")
        ]));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await FindAccountAsync(email)).Should().BeNull("a forged form creates nothing");
    }

    [Test]
    public async Task Register_WithANicknameTakenInAnotherCase_ShouldSaySoOnThePage_AndMakeNoAccount()
    {
        TestLog.Arrange("a nickname someone registered (not confirmed yet — a nickname is held all the same)");
        var nickname = UniqueNickname("taken");
        await RegisterAsync(CreateClient(), UniqueEmail("name-holder"), nickname: nickname);
        var email = UniqueEmail("name-late");

        TestLog.Act("register another address under the nickname in capitals");
        var response = await RegisterAsync(CreateClient(), email, nickname: nickname.ToUpperInvariant());

        TestLog.Assert("the page says the nickname is taken; no account, so the address registers under another one");
        var page = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest, page);
        page.Should().Contain("nickname is taken");
        (await QueuedConfirmationEmailsAsync(email)).Should().BeEmpty();
        (await RegisterAsync(CreateClient(), email)).StatusCode.Should().Be(HttpStatusCode.Redirect);
    }

    [Test]
    public async Task Register_WithANicknameKeptForThePlatform_ShouldSaySoOnThePage_AndMakeNoAccount()
    {
        var email = UniqueEmail("name-kept");

        var response = await RegisterAsync(CreateClient(), email, nickname: "Support");

        var page = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest, page);
        page.Should().Contain("kept for the platform");
        (await QueuedConfirmationEmailsAsync(email)).Should().BeEmpty();
    }

    [Test]
    public async Task Register_WithInvalidFields_ShouldShowEachProblem_AndKeepWhatWasTyped()
    {
        var response = await RegisterAsync(CreateClient(), "not-an-email", password: "short", nickname: "");

        var page = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest, page);
        CountOf("<li>", page).Should().Be(3, "the address, the password and the nickname are each wrong");
        page.Should().Contain("value=\"not-an-email\"", "the address is kept for the next try")
            .And.NotContain("value=\"short\"", "a password is never sent back");
    }

    [Test]
    public async Task Register_WithAPasswordOneShortOfTheRule_ShouldBeRefused_AndWithOneAsLongAsTheRule_Accepted()
    {
        var email = UniqueEmail("password-rule");

        TestLog.Act($"register with a password of {Passwords.MinLength - 1} characters");
        var refused = await RegisterAsync(CreateClient(), email, password: Password[..(Passwords.MinLength - 1)]);

        TestLog.Assert("the page names the rule, and no account is made");
        var page = await refused.Content.ReadAsStringAsync();
        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest, page);
        page.Should().Contain($"at least {Passwords.MinLength} characters");
        (await FindAccountAsync(email)).Should().BeNull();

        TestLog.Act($"the same address with a password of {Passwords.MinLength} characters");
        var accepted = await RegisterAsync(CreateClient(), email, password: Password[..Passwords.MinLength]);

        TestLog.Assert("on to \"check your email\"");
        accepted.StatusCode.Should().Be(HttpStatusCode.Redirect, await accepted.Content.ReadAsStringAsync());
    }

    [Test]
    public async Task Register_WithAPasswordOneLongerThanTheRule_ShouldBeRefused_AndWithOneAsLongAsTheRule_Accepted()
    {
        var email = UniqueEmail("password-longest");
        var longest = Convert.ToBase64String(RandomNumberGenerator.GetBytes(Passwords.MaxLength / 4 * 3));

        TestLog.Act($"register with a password of {Passwords.MaxLength + 1} characters");
        var refused = await RegisterAsync(CreateClient(), email, password: longest + "x");

        TestLog.Assert("the page names the rule, and no account is made");
        var page = await refused.Content.ReadAsStringAsync();
        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest, page);
        page.Should().Contain($"{Passwords.MaxLength} characters or fewer");
        (await FindAccountAsync(email)).Should().BeNull();

        TestLog.Act($"the same address with a password of {Passwords.MaxLength} characters");
        var accepted = await RegisterAsync(CreateClient(), email, password: longest);

        TestLog.Assert("on to \"check your email\"");
        longest.Length.Should().Be(Passwords.MaxLength);
        accepted.StatusCode.Should().Be(HttpStatusCode.Redirect, await accepted.Content.ReadAsStringAsync());
    }

    [Test]
    public async Task Register_WithAnAddressOneLongerThanTheRule_ShouldBeRefused_AndWithOneAsLongAsTheRule_Accepted()
    {
        const string domain = "@test.com";
        var longest = $"a{Guid.NewGuid():N}".PadRight(EmailAddresses.MaxLength - domain.Length, 'a') + domain;
        var tooLong = "b" + longest;

        var refused = await RegisterAsync(CreateClient(), tooLong);
        var accepted = await RegisterAsync(CreateClient(), longest);

        var page = await refused.Content.ReadAsStringAsync();
        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest, page);
        page.Should().Contain($"{EmailAddresses.MaxLength} characters or fewer");
        (await FindAccountAsync(tooLong)).Should().BeNull();
        longest.Length.Should().Be(EmailAddresses.MaxLength);
        accepted.StatusCode.Should().Be(HttpStatusCode.Redirect, await accepted.Content.ReadAsStringAsync());
    }

    [Test]
    public async Task Register_WithAnObviousPassword_ShouldBeRefused_SayingWhy()
    {
        var email = UniqueEmail("obvious");

        var response = await RegisterAsync(CreateClient(), email, password: "qwerty-qwerty-qwerty");

        var page = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest, page);
        page.Should().Contain(DomainErrors.Account.PasswordObviousMessage);
        (await FindAccountAsync(email)).Should().BeNull();
    }

    [Test]
    public async Task Register_WithTheNicknameInsideThePassword_ShouldBeRefused_SayingWhy()
    {
        var email = UniqueEmail("holds-name");
        var nickname = UniqueNickname("name");

        var response = await RegisterAsync(CreateClient(), email, password: $"my-{nickname}-pass", nickname: nickname);

        var page = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest, page);
        page.Should().Contain(DomainErrors.Account.PasswordHoldsNameMessage);
        (await FindAccountAsync(email)).Should().BeNull();
    }

    [Test]
    public async Task RegisterPage_ShouldOfferARandomPassword_ByAScriptServedToAnyone()
    {
        var page = await CreateClient().GetStringAsync("/register");

        page.Should().Contain("<button type=\"button\" data-generates=\"password\" hidden>")
            .And.Contain("<script src=\"/account.js\" defer></script>");
        using var script = await CreateClient().GetAsync("/account.js");
        script.StatusCode.Should().Be(HttpStatusCode.OK);
        script.Content.Headers.ContentType!.MediaType.Should().Be("text/javascript");
    }

    [Test]
    public void TheWebRoot_ShouldHoldTheAccountPagesScriptAlone()
    {
        // Whatever lies in wwwroot is served to anyone, before authentication: a file is put there only on purpose.
        var entries = Factory.Services.GetRequiredService<IWebHostEnvironment>().WebRootFileProvider
            .GetDirectoryContents(string.Empty)
            .Select(entry => entry.Name);

        entries.Should().BeEquivalentTo(["account.js"]);
    }

    [Test]
    public async Task RegisterPage_ShouldTellTheBrowserTheRulesOfThePasswordAndTheNickname()
    {
        var page = await CreateClient().GetStringAsync("/register");

        InputOf(page, "password").Should()
            .Contain($"minlength=\"{Passwords.MinLength}\"").And.Contain($"maxlength=\"{Passwords.MaxLength}\"");
        InputOf(page, "nickname").Should()
            .Contain($"minlength=\"{Nicknames.MinLength}\"").And.Contain($"maxlength=\"{Nicknames.MaxLength}\"");
    }

    // ── confirmation by the link ─────────────────────────────────────────────────────────────────

    [Test]
    public async Task ConfirmationLink_ShouldConfirm_LeadToSignIn_AndStayHarmlessWhenOpenedAgain()
    {
        TestLog.Arrange("a registration on its way to the app's sign-in");
        var client = CreateClient();
        var email = UniqueEmail("confirm");
        await RegisterAsync(client, email, returnUrl: AuthorizeReturnUrl);
        var link = (await QueuedConfirmationEmailsAsync(email)).Single().Link;
        var signIn = $"/login?confirmed=true&returnUrl={Uri.EscapeDataString(AuthorizeReturnUrl)}";

        TestLog.Act("open the link");
        var response = await client.GetAsync(link);

        TestLog.Assert("on to sign-in, which now works");
        response.StatusCode.Should().Be(HttpStatusCode.Redirect, await response.Content.ReadAsStringAsync());
        response.Headers.Location!.OriginalString.Should().Be(signIn);
        (await PostLoginAsync(CreateClient(), email, Password)).StatusCode.Should().Be(HttpStatusCode.Redirect);

        TestLog.Act("open it again (a second click, or a mail scanner first)");
        var again = await CreateClient().GetAsync(link);

        TestLog.Assert("the same way on to sign-in");
        again.StatusCode.Should().Be(HttpStatusCode.Redirect);
        again.Headers.Location!.OriginalString.Should().Be(signIn);
    }

    [Test]
    public async Task ConfirmationLink_Tampered_ShouldShowTheFailurePage_WithAWayToANewEmail()
    {
        var client = CreateClient();
        var email = UniqueEmail("tampered");
        await RegisterAsync(client, email);
        var userId = (await QueuedConfirmationEmailsAsync(email)).Single().UserId;

        var response = await client.GetAsync($"/confirm-email?userId={userId}&token=forged");

        var page = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest, page);
        page.Should().Contain("action=\"/resend-confirmation\"");
        (await FindAccountAsync(email))!.EmailConfirmed.Should().BeFalse();
    }

    // ── sending the email again ──────────────────────────────────────────────────────────────────

    [Test]
    public async Task Resend_ShouldKillTheEarlierLink_AndTheNewOneShouldConfirm()
    {
        TestLog.Arrange("a registration, its email's cooldown over");
        var client = CreateClient();
        var email = UniqueEmail("resend");
        await RegisterAsync(client, email, returnUrl: AuthorizeReturnUrl);
        var first = (await QueuedConfirmationEmailsAsync(email)).Single();
        EndTheEmailCooldown();

        TestLog.Act("ask for the email again");
        var response = await ResendAsync(client, email);

        TestLog.Assert("the usual answer, and a second email, still carrying the return address");
        response.Headers.Location!.OriginalString.Should().Be(ResentLocation);
        var emails = await QueuedConfirmationEmailsAsync(email);
        emails.Should().HaveCount(2);
        emails[1].ReturnUrl.Should().Be(AuthorizeReturnUrl);

        TestLog.Assert("the first link no longer works, the new one confirms");
        (await client.GetAsync(first.Link)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await client.GetAsync(emails[1].Link)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        (await FindAccountAsync(email))!.EmailConfirmed.Should().BeTrue();
    }

    [Test]
    public async Task Resend_WithinTheCooldown_ShouldSendNothing_AndKeepTheLinkAlive()
    {
        var client = CreateClient();
        var email = UniqueEmail("cooldown");
        await RegisterAsync(client, email);

        var response = await ResendAsync(client, email);

        response.Headers.Location!.OriginalString.Should().Be(ResentLocation);
        var only = (await QueuedConfirmationEmailsAsync(email)).Should().ContainSingle("registration has just sent one").Subject;
        (await client.GetAsync(only.Link)).StatusCode.Should().Be(HttpStatusCode.Redirect, "its link was not replaced");
    }

    [Test]
    public async Task Resend_ForAnAddressWithNothingToConfirm_ShouldAnswerTheSame_AndSendNothing()
    {
        TestLog.Arrange("an unknown address, a confirmed account and a banned unconfirmed one, all past the cooldown");
        var client = CreateClient();
        var unknown = UniqueEmail("unknown");
        var confirmed = UniqueEmail("confirmed");
        await RegisterAndConfirmAsync(client, confirmed);
        var banned = UniqueEmail("banned");
        await RegisterAsync(client, banned);
        var bannedId = (await QueuedConfirmationEmailsAsync(banned)).Single().UserId;
        await BanAsync(bannedId);
        EndTheEmailCooldown();

        foreach (var (address, emailsBefore) in new[] { (unknown, 0), (confirmed, 1), (banned, 1) })
        {
            TestLog.Act($"ask for the email again: {address}");
            var response = await ResendAsync(client, address);

            TestLog.Assert("the usual answer, no email");
            response.StatusCode.Should().Be(HttpStatusCode.Redirect);
            response.Headers.Location!.OriginalString.Should().Be(ResentLocation);
            (await QueuedConfirmationEmailsAsync(address)).Should().HaveCount(emailsBefore);
        }
    }

    // ── the return address and encoding ──────────────────────────────────────────────────────────

    [TestCase("https://evil.example/")]
    [TestCase("//evil.example/")]
    [TestCase("/\\evil.example/")]
    [TestCase("/\t/evil.example/")]
    public async Task SignIn_ShouldNotFollowAReturnAddressOffThisHost(string returnUrl)
    {
        var client = CreateClient();
        var email = UniqueEmail("redirect");
        await RegisterAndConfirmAsync(client, email);

        var response = await PostLoginAsync(client, email, Password, returnUrl);

        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        response.Headers.Location!.OriginalString.Should().Be(DefaultReturnUrl, "an address off this host is not followed");
    }

    [Test]
    public async Task SignIn_ShouldFollowALocalReturnAddress()
    {
        var client = CreateClient();
        var email = UniqueEmail("local");
        await RegisterAndConfirmAsync(client, email);

        var response = await PostLoginAsync(client, email, Password, AuthorizeReturnUrl);

        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        response.Headers.Location!.OriginalString.Should().Be(AuthorizeReturnUrl);
    }

    [TestCase("/login")]
    [TestCase("/register")]
    [TestCase("/register/sent")]
    [TestCase("/confirm-email")]
    [TestCase("/forgot-password")]
    [TestCase("/forgot-password/sent")]
    [TestCase("/reset-password")]
    public async Task Pages_ShouldEncodeTheReturnAddress(string page)
    {
        const string markup = "/\"><script>alert(1)</script>";

        var response = await CreateClient().GetAsync($"{page}?returnUrl={Uri.EscapeDataString(markup)}");

        var html = await response.Content.ReadAsStringAsync();
        html.Should().Contain("returnUrl", "the page carries the return address on")
            .And.NotContain("<script>alert(1)</script>", "it is written encoded, never as markup");
    }

    // ── the brand ────────────────────────────────────────────────────────────────────────────────

    [TestCase("/login")]
    [TestCase("/register")]
    public async Task Pages_ShouldCarryTheBrandOfTheSettings(string page)
    {
        var html = await (await CreateClient().GetAsync(page)).Content.ReadAsStringAsync();

        html.Should().Contain("<title>", "the page has a title").And.Contain("Test Platform</title>")
            .And.Contain("<p class=\"brand\">Test Platform</p>");
    }

    [Test]
    public void WithoutABrand_TheServiceShouldNotStart_NamingTheKey()
    {
        using var service = Factory.WithWebHostBuilder(builder => builder.UseSetting("Branding:Name", ""));

        var start = () => service.Server;

        start.Should().Throw<Exception>().Where(failure => failure.ToString().Contains("Branding:Name is required"));
    }

    private const string ResentLocation = "/register/sent?resent=true&returnUrl=%2Fconnect%2Fauthorize%3Fclient_id%3Duser-bff%26scope%3Dopenid";

    /// <summary>The app's address a sign-in lands on without a return address to follow (appsettings).</summary>
    private const string DefaultReturnUrl = "http://localhost:5200/";

    /// <summary>Moves the service's clock past the confirmation email's cooldown.</summary>
    private void EndTheEmailCooldown()
        => _clock.Advance(Factory.Services.GetRequiredService<IOptions<AuthOptions>>().Value.ConfirmationEmailCooldown + TimeSpan.FromSeconds(1));

    private static Task<HttpResponseMessage> ResendAsync(HttpClient client, string email)
        => SubmitFormAsync(client, "/register/sent", "/resend-confirmation", ("email", email), ("returnUrl", AuthorizeReturnUrl));

    private async Task<IdentityUser<Guid>?> FindAccountAsync(string email)
    {
        using var scope = Factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser<Guid>>>().FindByEmailAsync(email);
    }

    /// <summary>Bans the account straight in the database, in the name of an admin account (the database holds a ban to one).</summary>
    private async Task BanAsync(Guid accountId)
    {
        var adminId = await CreateBareAccountAsync("banning-admin");
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        db.PlayerProfiles.Single(p => p.Id == accountId).Ban(adminId, "Spam", _clock.GetUtcNow().UtcDateTime);
        await db.SaveChangesAsync();
    }

    private static int CountOf(string fragment, string text)
        => (text.Length - text.Replace(fragment, string.Empty, StringComparison.Ordinal).Length) / fragment.Length;
}
