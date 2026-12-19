using System.Net;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;
using Platform.Shared.Testing;
using TurnBasedGame.Contracts.IdentityService;
using TurnBasedGame.IdentityService.Application.Auth;
using TurnBasedGame.IdentityService.Domain.Entities;
using TurnBasedGame.IdentityService.Domain.Errors;
using TurnBasedGame.IdentityService.Infrastructure.Data;

namespace TurnBasedGame.IdentityService.Integration.Tests;

/// <summary>
/// An account's passkeys on its security page, signed in here: a key is added or removed only by a link emailed to the
/// account's address — one request at a time, one email per cooldown — which works signed in to the same account; the page
/// that adds one has the device make it (a software authenticator here; the ceremony is Identity's own). A key is kept
/// without its raw registration; removing one ends the account's other sign-ins, adding one leaves them.
/// </summary>
[TestFixture]
public sealed class PasskeyTests : IdentityIntegrationTestBase
{
    private const string SecurityPage = "/account/security";

    /// <summary>The service's clock: a test moves it past the emails' cooldown instead of waiting.</summary>
    private readonly FakeTimeProvider _clock = new(DateTimeOffset.UtcNow);

    private readonly AccountWritesAtOnce _writesAtOnce = new();

    // The lines a refused key leaves, Warnings both, are read from this provider.
    protected override void ConfigureTestServices(IServiceCollection services)
    {
        services.AddSingleton<TimeProvider>(_clock).AddLogging(logging => logging.AddFakeLogging());
        services.ConfigureDbContext<IdentityDbContext>(options => options.AddInterceptors(_writesAtOnce));
    }

    /// <summary>Just past the cooldown of the passkeys' emails.</summary>
    private TimeSpan Cooldown =>
        Factory.Services.GetRequiredService<IOptions<AuthOptions>>().Value.PasskeyChangeEmailCooldown + TimeSpan.FromSeconds(1);

    [Test]
    public async Task AKeyAddedByTheEmailedLink_ShouldShowOnTheSecurityPage_KeptWithoutItsRawRegistration()
    {
        TestLog.Arrange("a player signed in here, and a device");
        var (client, email, accountId) = await SignedInAsync("adds");
        using var device = new SoftwareAuthenticator();

        TestLog.Act("the player asks for the link, opens it and has the device make the key");
        var added = await AddPasskeyAsync(client, email, device, "Laptop");

        TestLog.Assert("back on the security page, which names the key; the account keeps its public key, not its registration");
        added.StatusCode.Should().Be(HttpStatusCode.Redirect, await added.Content.ReadAsStringAsync());
        added.Headers.Location!.OriginalString.Should().Be($"{SecurityPage}?notice=Added");
        (await client.GetStringAsync(added.Headers.Location)).Should().Contain("The passkey is added").And.Contain("Laptop");
        var kept = (await KeysAsync(accountId)).Should().ContainSingle().Subject;
        kept.CredentialId.Should().Equal(device.CredentialId);
        kept.PublicKey.Should().NotBeEmpty();
        var record = (await KeptPasskeysAsync(accountId)).Should().ContainSingle().Subject;
        record.Data.AttestationObject.Should().BeEmpty("the raw registration may name the device");
        record.Data.ClientDataJson.Should().BeEmpty();
    }

    [Test]
    public async Task TheOptionsOfANewKey_ShouldAskForAKeyFoundByItself_ThePersonVerified_AndNoAttestation()
    {
        TestLog.Arrange("a player's link to add a key");
        var (client, email, _) = await SignedInAsync("options");
        (await SubmitFormAsync(client, SecurityPage, "/account/security/passkeys/ask-to-add")).StatusCode.Should().Be(HttpStatusCode.Redirect);
        var link = (await QueuedPasskeyAdditionsAsync(email)).Single();
        var token = System.Web.HttpUtility.ParseQueryString(new Uri(new Uri(Origin), link).Query)["token"];

        TestLog.Act("its page fetches the options");
        var options = JsonNode.Parse(await (await SubmitFormAsync(client, link, "/account/security/passkeys/creation-options", ("token", token)))
            .Content.ReadAsStringAsync())!;

        TestLog.Assert("bound to this service's host, a discoverable key, the person verified, no attestation");
        options["rp"]!["id"]!.GetValue<string>().Should().Be("localhost");
        options["authenticatorSelection"]!["residentKey"]!.GetValue<string>().Should().Be("required");
        options["authenticatorSelection"]!["userVerification"]!.GetValue<string>().Should().Be("required");
        options["attestation"]!.GetValue<string>().Should().Be("none");
    }

    [Test]
    public async Task AddingAKey_ShouldLeaveTheOtherSignInsAlone_AndItsLinkWorkOnce()
    {
        TestLog.Arrange("a player signed in here in two browsers");
        var (client, email, accountId) = await SignedInAsync("adds-once");
        var otherBrowser = CreateClient();
        (await PostLoginAsync(otherBrowser, email, Password)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        using var device = new SoftwareAuthenticator();

        TestLog.Act("a key is added in one of them, and its link opened again");
        (await AddPasskeyAsync(client, email, device)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        var again = await client.GetAsync((await QueuedPasskeyAdditionsAsync(email)).Single());

        TestLog.Assert("the other browser is still signed in; nothing is published; the link no longer works");
        (await otherBrowser.GetAsync(SecurityPage)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await OutboxEventsAsync<AccountCredentialsChangedEvent>()).Should().NotContain(e => e.AccountId == accountId);
        again.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await again.Content.ReadAsStringAsync()).Should().Contain("This link does not work");
    }

    [Test]
    public async Task ANewRequest_ShouldKillTheEarlierLink_AndWithinTheCooldownNoneGoesOut()
    {
        TestLog.Arrange("a player who asked for a link");
        var (client, email, _) = await SignedInAsync("requests");
        (await SubmitFormAsync(client, SecurityPage, "/account/security/passkeys/ask-to-add")).StatusCode.Should().Be(HttpStatusCode.Redirect);

        TestLog.Act("asks again at once, then once the cooldown is over");
        var withinTheCooldown = await SubmitFormAsync(client, SecurityPage, "/account/security/passkeys/ask-to-add");
        _clock.Advance(Cooldown);
        (await SubmitFormAsync(client, SecurityPage, "/account/security/passkeys/ask-to-add")).StatusCode.Should().Be(HttpStatusCode.Redirect);

        TestLog.Assert("refused within it, saying so; after it the new link works and the earlier one no longer");
        withinTheCooldown.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await withinTheCooldown.Content.ReadAsStringAsync()).Should().Contain(DomainErrors.Account.PasskeyChangeCoolingDownMessage);
        var links = await QueuedPasskeyAdditionsAsync(email);
        links.Should().HaveCount(2);
        (await client.GetAsync(links[0])).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await client.GetAsync(links[1])).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Test]
    public async Task AKeyMadeAtAnotherOrigin_ShouldBeRefused_AndKeepTheLink()
    {
        TestLog.Arrange("a player's link to add a key, and a device answering a page of another site");
        var (client, email, accountId) = await SignedInAsync("phished");
        using var device = new SoftwareAuthenticator();

        TestLog.Act("the key is posted");
        var refused = await AddPasskeyAsync(client, email, device, origin: "https://elsewhere.example");

        TestLog.Assert("the page says so, no key is kept, and the link still works");
        var page = await refused.Content.ReadAsStringAsync();
        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest, page);
        page.Should().Contain(DomainErrors.Account.PasskeyNotCreatedMessage);
        (await KeysAsync(accountId)).Should().BeEmpty();
        (await client.GetAsync((await QueuedPasskeyAdditionsAsync(email)).Single())).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Test]
    public async Task RemovingAKey_ByTheEmailedLink_ShouldEndTheOtherSignIns_AndKeepThisBrowsers()
    {
        TestLog.Arrange("a player with a key, signed in here and in the player app elsewhere");
        var client = CreateClient();
        var email = UniqueEmail("removes");
        var accountId = await RegisterAndConfirmAsync(client, email);
        var tokens = await CompleteAuthorizationCodeFlowAsync(CreateClient(), email);
        (await PostLoginAsync(client, email, Password)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        using var device = new SoftwareAuthenticator();
        (await AddPasskeyAsync(client, email, device, "Phone")).StatusCode.Should().Be(HttpStatusCode.Redirect);
        _clock.Advance(Cooldown);

        TestLog.Act("the player asks to remove it and follows the emailed link");
        (await SubmitFormAsync(client, SecurityPage, "/account/security/passkeys/ask-to-remove", ("id", device.Id)))
            .StatusCode.Should().Be(HttpStatusCode.Redirect);
        var link = (await QueuedPasskeyRemovalsAsync(email)).Single();
        (await client.GetStringAsync(link)).Should().Contain("Phone");
        var removed = await RemovePasskeyByLinkAsync(client, link);

        TestLog.Assert("the key is gone; the refresh token is refused and the change published; this browser stays");
        removed.StatusCode.Should().Be(HttpStatusCode.Redirect, await removed.Content.ReadAsStringAsync());
        removed.Headers.Location!.OriginalString.Should().Be($"{SecurityPage}?notice=Removed");
        (await KeysAsync(accountId)).Should().BeEmpty();
        (await RefreshAsync(CreateClient(), tokens.refresh_token!)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await OutboxEventsAsync<AccountCredentialsChangedEvent>()).Should().ContainSingle(e => e.AccountId == accountId);
        (await client.GetAsync(SecurityPage)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Test]
    public async Task ARemovalLinkPostedTwiceAtOnce_ShouldRemoveOnce_TheOtherToldItDoesNotWork()
    {
        TestLog.Arrange("a player with a key and the link removing it");
        var (client, email, accountId) = await SignedInAsync("removes-twice");
        using var device = new SoftwareAuthenticator();
        (await AddPasskeyAsync(client, email, device)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        _clock.Advance(Cooldown);
        (await SubmitFormAsync(client, SecurityPage, "/account/security/passkeys/ask-to-remove", ("id", device.Id)))
            .StatusCode.Should().Be(HttpStatusCode.Redirect);
        var link = (await QueuedPasskeyRemovalsAsync(email)).Single();
        var query = System.Web.HttpUtility.ParseQueryString(new Uri(new Uri(Origin), link).Query);

        TestLog.Act("its button pressed twice: both posts past the link's checks before either writes");
        _writesAtOnce.Arm();
        var answers = await SubmitFormTwiceAtOnceAsync(
            client, link, "/account/security/passkeys/remove", ("id", query["id"]), ("token", query["token"]));

        TestLog.Assert("one removed the key; the other is the page of a link that does not work");
        await ShouldBeOneDoneTheOtherSpentAsync(answers);
        (await KeysAsync(accountId)).Should().BeEmpty();
    }

    [Test]
    public async Task AnAdditionLinkPostedTwiceAtOnce_ShouldAddOnce_TheOtherToldItDoesNotWork()
    {
        TestLog.Arrange("a player's link adding a key, the key made by the device");
        var (client, email, accountId) = await SignedInAsync("adds-twice");
        (await SubmitFormAsync(client, SecurityPage, "/account/security/passkeys/ask-to-add")).StatusCode.Should().Be(HttpStatusCode.Redirect);
        var link = (await QueuedPasskeyAdditionsAsync(email)).Single();
        var token = System.Web.HttpUtility.ParseQueryString(new Uri(new Uri(Origin), link).Query)["token"];
        var options = await SubmitFormAsync(client, link, "/account/security/passkeys/creation-options", ("token", token));
        using var device = new SoftwareAuthenticator();
        var credential = device.Create(await options.Content.ReadAsStringAsync(), Origin);

        TestLog.Act("the key posted twice: both posts past the link's checks before either writes");
        _writesAtOnce.Arm();
        var answers = await SubmitFormTwiceAtOnceAsync(
            client, link, "/account/security/passkeys/add", ("token", token), ("credentialJson", credential));

        TestLog.Assert("one added the key; the other is the page of a link that does not work");
        await ShouldBeOneDoneTheOtherSpentAsync(answers);
        (await KeysAsync(accountId)).Should().ContainSingle();
    }

    [Test]
    public async Task TheLinks_ShouldWorkOnlySignedInToTheirAccount()
    {
        TestLog.Arrange("a player's link to add a key, a browser not signed in and a browser of another account");
        var (client, email, _) = await SignedInAsync("own-links");
        (await SubmitFormAsync(client, SecurityPage, "/account/security/passkeys/ask-to-add")).StatusCode.Should().Be(HttpStatusCode.Redirect);
        var link = (await QueuedPasskeyAdditionsAsync(email)).Single();
        var (stranger, _, _) = await SignedInAsync("stranger");

        TestLog.Act("each opens the link");
        var anonymous = await CreateClient().GetAsync(link);
        var anotherAccount = await stranger.GetAsync(link);

        TestLog.Assert("without a sign-in — to the sign-in; another account's — it does not work");
        anonymous.StatusCode.Should().Be(HttpStatusCode.Redirect);
        anonymous.Headers.Location!.AbsolutePath.Should().Be("/login");
        anotherAccount.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Test]
    public async Task TheKeyPastTheLimit_ShouldBeRefused()
    {
        TestLog.Arrange($"a player with {Passkeys.MaxPerAccount} keys");
        var (client, email, accountId) = await SignedInAsync("limit");
        for (var key = 0; key < Passkeys.MaxPerAccount; key++)
        {
            using var device = new SoftwareAuthenticator();
            (await AddPasskeyAsync(client, email, device)).StatusCode.Should().Be(HttpStatusCode.Redirect);
            _clock.Advance(Cooldown);
        }

        TestLog.Act("the player asks for one more");
        var refused = await SubmitFormAsync(client, SecurityPage, "/account/security/passkeys/ask-to-add");

        TestLog.Assert("refused, saying why");
        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await refused.Content.ReadAsStringAsync()).Should().Contain(DomainErrors.Account.TooManyPasskeysMessage);
        (await KeysAsync(accountId)).Should().HaveCount(Passkeys.MaxPerAccount);
    }

    [Test]
    public async Task AKey_ShouldSignIn_WithoutAnAddressOrPassword_AndTheSecurityPageTellWhen()
    {
        TestLog.Arrange("a player with a key");
        var (client, email, accountId) = await SignedInAsync("signs-in");
        using var device = new SoftwareAuthenticator();
        (await AddPasskeyAsync(client, email, device, "Laptop")).StatusCode.Should().Be(HttpStatusCode.Redirect);

        TestLog.Act("a browser not signed in signs in with the key");
        var browser = CreateClient();
        var signedIn = await SignInWithPasskeyAsync(browser, device, accountId);

        TestLog.Assert("signed in: an app's sign-in passes without the password; the page tells the key's last sign-in");
        signedIn.StatusCode.Should().Be(HttpStatusCode.Redirect, await signedIn.Content.ReadAsStringAsync());
        (await browser.GetAsync(AuthorizationRequest(BffClient.User).Path)).Headers.Location!.ToString()
            .Should().StartWith(BffClient.User.RedirectUri);
        (await browser.GetStringAsync(SecurityPage)).Should().Contain("Laptop").And.NotContain("Never");
    }

    // A key kept from one run to the next (the E2E suite's owner's) counts no signature: the service takes a count of zero
    // as a key that keeps none, at every sign-in.
    [Test]
    public async Task AKeyThatCountsNoSignature_ShouldSignInAgainAndAgain()
    {
        TestLog.Arrange("a player with a key that keeps no count of its signatures");
        var (client, email, accountId) = await SignedInAsync("counts-none");
        using var made = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var device = new SoftwareAuthenticator(made.ExportPkcs8PrivateKey(), RandomNumberGenerator.GetBytes(16));
        (await AddPasskeyAsync(client, email, device)).StatusCode.Should().Be(HttpStatusCode.Redirect);

        TestLog.Act("the key signs in, and again in another browser");
        var first = await SignInWithPasskeyAsync(CreateClient(), device, accountId);
        var second = await SignInWithPasskeyAsync(CreateClient(), device, accountId);

        TestLog.Assert("both sign in");
        first.StatusCode.Should().Be(HttpStatusCode.Redirect, await first.Content.ReadAsStringAsync());
        second.StatusCode.Should().Be(HttpStatusCode.Redirect, await second.Content.ReadAsStringAsync());
    }

    [Test]
    public async Task AKey_ShouldSignInAnAccountLockedByWrongPasswords()
    {
        TestLog.Arrange("a player with a key, locked by wrong passwords");
        var (client, email, accountId) = await SignedInAsync("locked");
        using var device = new SoftwareAuthenticator();
        (await AddPasskeyAsync(client, email, device)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        for (var attempt = 0; attempt < 5; attempt++)
        {
            (await PostLoginAsync(CreateClient(), email, "WrongPassword")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }

        TestLog.Act("the key signs in");
        var signedIn = await SignInWithPasskeyAsync(CreateClient(), device, accountId);

        TestLog.Assert("it does: the lock guards the password, which a key cannot be guessing");
        signedIn.StatusCode.Should().Be(HttpStatusCode.Redirect, await signedIn.Content.ReadAsStringAsync());
    }

    [Test]
    public async Task AKey_ShouldNotSignInABannedAccount()
    {
        TestLog.Arrange("a player with a key, banned by an admin");
        var (client, email, accountId) = await SignedInAsync("banned");
        using var device = new SoftwareAuthenticator();
        (await AddPasskeyAsync(client, email, device)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        var admin = await RegisterConfirmAndGetTokenAsync(CreateClient(), UniqueEmail("ban-admin"), admin: true);
        (await CreateClient().SendAsync(Bearer(HttpMethod.Post, $"/admin/accounts/{accountId}/ban", admin, new { reason = "Spam" })))
            .IsSuccessStatusCode.Should().BeTrue();

        TestLog.Act("the key signs in");
        var refused = await SignInWithPasskeyAsync(CreateClient(), device, accountId);

        TestLog.Assert("refused as the sign-in refuses a banned account, its line the same Warning");
        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await refused.Content.ReadAsStringAsync()).Should().Contain(DomainErrors.Account.Banned().Message);
        Factory.Services.GetFakeLogCollector().GetSnapshot().Should().ContainSingle(line => line.Id.Name == "BannedAccountRefused"
                && line.StructuredState!.Contains(new KeyValuePair<string, string?>("TargetUserId", accountId.ToString())))
            .Which.Level.Should().Be(LogLevel.Warning);
    }

    [Test]
    public async Task APasswordReset_ShouldLeaveTheKeys()
    {
        TestLog.Arrange("a player with a key");
        var (client, email, accountId) = await SignedInAsync("reset-keeps");
        using var device = new SoftwareAuthenticator();
        (await AddPasskeyAsync(client, email, device)).StatusCode.Should().Be(HttpStatusCode.Redirect);

        TestLog.Act("the password is reset by an emailed link");
        (await ForgotPasswordAsync(CreateClient(), email)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        var link = (await QueuedPasswordResetsAsync(email)).Single().Link;
        (await ResetPasswordAsync(CreateClient(), link, "another-test-passphrase")).StatusCode.Should().Be(HttpStatusCode.Redirect);

        TestLog.Assert("the key stays and still signs in — a mailbox alone gives no key");
        (await KeysAsync(accountId)).Should().ContainSingle();
        (await SignInWithPasskeyAsync(CreateClient(), device, accountId)).StatusCode.Should().Be(HttpStatusCode.Redirect);
    }

    [Test]
    public async Task AKeySignedForAnotherSite_ShouldNotSignIn()
    {
        TestLog.Arrange("a player with a key, and a sign-in signed on a page of another site");
        var (client, email, accountId) = await SignedInAsync("phished-sign-in");
        using var device = new SoftwareAuthenticator();
        (await AddPasskeyAsync(client, email, device)).StatusCode.Should().Be(HttpStatusCode.Redirect);

        TestLog.Act("it is posted");
        var before = Factory.Services.GetFakeLogCollector().GetSnapshot().Count(line => line.Id.Name == "PasskeyRefused");
        var refused = await SignInWithPasskeyAsync(CreateClient(), device, accountId, origin: "https://elsewhere.example");

        TestLog.Assert("refused, and a line says so");
        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await refused.Content.ReadAsStringAsync()).Should().Contain(DomainErrors.Account.PasskeySignInFailedMessage);
        Factory.Services.GetFakeLogCollector().GetSnapshot().Where(line => line.Id.Name == "PasskeyRefused")
            .Should().HaveCount(before + 1).And.OnlyContain(line => line.Level == LogLevel.Warning);
    }

    [Test]
    public async Task AMailboxAlone_ShouldNotSwapTheKeysOfAnAdmin()
    {
        TestLog.Arrange("an admin with a key — its first, added by the emailed link in a sign-in with the password");
        var (client, email, accountId) = await SignedInAsync("admin-keys");
        await AssignAdminRoleAsync(accountId);
        using var device = new SoftwareAuthenticator();
        (await AddPasskeyAsync(client, email, device)).StatusCode.Should().Be(HttpStatusCode.Redirect);

        TestLog.Act("someone with the mailbox resets the password, signs in with it, asks to remove the key and to add one");
        (await ForgotPasswordAsync(CreateClient(), email)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        var link = (await QueuedPasswordResetsAsync(email)).Single().Link;
        (await ResetPasswordAsync(CreateClient(), link, "another-test-passphrase")).StatusCode.Should().Be(HttpStatusCode.Redirect);
        var intruder = CreateClient();
        (await PostLoginAsync(intruder, email, "another-test-passphrase")).StatusCode.Should().Be(HttpStatusCode.Redirect);
        _clock.Advance(Cooldown);
        var remove = await SubmitFormAsync(intruder, SecurityPage, "/account/security/passkeys/ask-to-remove", ("id", device.Id));
        var add = await SubmitFormAsync(intruder, SecurityPage, "/account/security/passkeys/ask-to-add");

        TestLog.Assert("both refused, saying why; the key stays, and no link went out");
        foreach (var refused in new[] { remove, add })
        {
            refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await refused.Content.ReadAsStringAsync()).Should().Contain(DomainErrors.Account.PasskeyChangeNeedsAPasskeyMessage);
        }

        (await KeysAsync(accountId)).Should().ContainSingle();
        (await QueuedPasskeyRemovalsAsync(email)).Should().BeEmpty();
        (await QueuedPasskeyAdditionsAsync(email)).Should().ContainSingle("the first key's link alone");
    }

    [Test]
    public async Task TheKeysOfAnAdmin_ShouldChangeInASignInWithOne_AndTheirLinksNotInAnother()
    {
        TestLog.Arrange("an admin with a key, signed in with it in one browser and with the password in another");
        var (client, email, accountId) = await SignedInAsync("admin-keyed");
        await AssignAdminRoleAsync(accountId);
        using var device = new SoftwareAuthenticator();
        (await AddPasskeyAsync(client, email, device)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        var keyed = CreateClient();
        (await SignInWithPasskeyAsync(keyed, device, accountId)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        _clock.Advance(Cooldown);

        TestLog.Act("the browser signed in with the key asks to add a second key; its link is opened in both");
        (await SubmitFormAsync(keyed, SecurityPage, "/account/security/passkeys/ask-to-add")).StatusCode.Should().Be(HttpStatusCode.Redirect);
        var addition = (await QueuedPasskeyAdditionsAsync(email))[^1];
        using var second = new SoftwareAuthenticator();
        var refusedAddition = await AddPasskeyByLinkAsync(client, addition, second);
        var added = await AddPasskeyByLinkAsync(keyed, addition, second);

        TestLog.Assert("refused in the password's sign-in, saying why, the link kept; carried out in the key's");
        refusedAddition.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await refusedAddition.Content.ReadAsStringAsync()).Should().Contain(DomainErrors.Account.PasskeyChangeNeedsAPasskeyMessage);
        added.StatusCode.Should().Be(HttpStatusCode.Redirect, await added.Content.ReadAsStringAsync());
        (await KeysAsync(accountId)).Should().HaveCount(2);

        TestLog.Act("the same browser asks to remove the second key; its link is opened in the password's sign-in");
        _clock.Advance(Cooldown);
        (await SubmitFormAsync(keyed, SecurityPage, "/account/security/passkeys/ask-to-remove", ("id", second.Id)))
            .StatusCode.Should().Be(HttpStatusCode.Redirect);
        var refusedRemoval = await RemovePasskeyByLinkAsync(client, (await QueuedPasskeyRemovalsAsync(email))[^1]);

        TestLog.Assert("refused there, saying why; both keys stay");
        refusedRemoval.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await refusedRemoval.Content.ReadAsStringAsync()).Should().Contain(DomainErrors.Account.PasskeyChangeNeedsAPasskeyMessage);
        (await KeysAsync(accountId)).Should().HaveCount(2);
    }

    [Test]
    public void ACooldownOfNoLength_ShouldStopTheStart_NamingItsKey()
    {
        using var service = Factory.WithWebHostBuilder(builder => builder.UseSetting("Auth:PasskeyChangeEmailCooldown", "00:00:00"));

        var start = () => service.Server;

        start.Should().Throw<Exception>().Where(failure => failure.ToString().Contains("Auth:PasskeyChangeEmailCooldown must be positive"));
    }

    /// <summary>The account's keys as the account system keeps them.</summary>
    [Test]
    public async Task AKeysName_AtItsLongest_ShouldBeKept_AndOneLongerRefused()
    {
        TestLog.Arrange("a player signed in here, the emailed link to add a key, and a device");
        var (client, email, accountId) = await SignedInAsync("key-name");
        using var device = new SoftwareAuthenticator();
        (await SubmitFormAsync(client, SecurityPage, "/account/security/passkeys/ask-to-add")).StatusCode.Should().Be(HttpStatusCode.Redirect);
        var link = (await QueuedPasskeyAdditionsAsync(email))[^1];
        var longest = new string('k', Passkeys.MaxNameLength);

        TestLog.Act("the key posted under a name one past the longest, then under the longest");
        var refused = await AddPasskeyByLinkAsync(client, link, device, longest + "k");
        var added = await AddPasskeyByLinkAsync(client, link, device, longest);

        TestLog.Assert("the first refused, the second kept under its name");
        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        added.StatusCode.Should().Be(HttpStatusCode.Redirect, await added.Content.ReadAsStringAsync());
        (await KeysAsync(accountId)).Should().ContainSingle().Which.Name.Should().Be(longest);
    }

    private async Task<IList<UserPasskeyInfo>> KeysAsync(Guid accountId)
    {
        using var scope = Factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser<Guid>>>();
        return await users.GetPasskeysAsync((await users.FindByIdAsync(accountId.ToString()))!);
    }

    /// <summary>The account's keys as the database keeps them — Identity's passkey info hands out no raw registration, so
    /// what is kept of it is read from the record.</summary>
    private async Task<List<IdentityUserPasskey<Guid>>> KeptPasskeysAsync(Guid accountId)
    {
        using var scope = Factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        return await context.Set<IdentityUserPasskey<Guid>>().AsNoTracking().Where(key => key.UserId == accountId).ToListAsync();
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
