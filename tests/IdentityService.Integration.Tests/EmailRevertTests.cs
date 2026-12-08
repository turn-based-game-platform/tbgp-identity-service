using System.Buffers.Text;
using System.Net;
using FluentAssertions;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;
using Platform.Shared.Testing;
using TurnBasedGame.IdentityService.Api.Pages;
using TurnBasedGame.IdentityService.Application.Abstractions;
using TurnBasedGame.IdentityService.Application.Auth;
using TurnBasedGame.IdentityService.Application.Commands.RemoveExpiredEmailReverts;
using TurnBasedGame.IdentityService.Domain.Entities;
using TurnBasedGame.IdentityService.Domain.Repositories;
using TurnBasedGame.IdentityService.Infrastructure.Data;
using TurnBasedGame.IdentityService.Infrastructure.Data.Configurations;
using TurnBasedGame.IdentityService.Infrastructure.Messaging;
using TurnBasedGame.IdentityService.Infrastructure.Repositories;

namespace TurnBasedGame.IdentityService.Integration.Tests;

/// <summary>
/// "It was not me — give my address back": the email telling the previous address of a change carries a link that works
/// without a sign-in (whoever changed the address may have changed the password too), a week, once. Its page changes nothing
/// on opening; its button gives the previous address back with a new password, ends whatever the account was signed in
/// with, and removes the keys added since the change. Each change has a link of its own: using one stops the links of the
/// later changes, never an earlier one. The scheduler removes a change's record once its week is over, used or not.
/// </summary>
[TestFixture]
public sealed class EmailRevertTests : IdentityIntegrationTestBase
{
    private const string NewPassword = "another-test-passphrase";

    /// <summary>The service's clock: a test moves it past a cooldown instead of waiting.</summary>
    private readonly FakeTimeProvider _clock = new(DateTimeOffset.UtcNow);

    private readonly AccountWritesAtOnce _writesAtOnce = new();

    protected override void ConfigureTestServices(IServiceCollection services)
    {
        services.AddSingleton<TimeProvider>(_clock);
        services.ConfigureDbContext<IdentityDbContext>(options => options.AddInterceptors(_writesAtOnce));
    }

    [Test]
    public async Task TheLinkPostedTwiceAtOnce_ShouldGiveTheAddressBackOnce_TheOtherToldItDoesNotWork()
    {
        TestLog.Arrange("a player whose address someone changed, and the link giving it back");
        var (taker, email, _) = await SignedInAsync("twice");
        var link = await ChangeAsync(taker, email, UniqueEmail("taken"));
        var query = System.Web.HttpUtility.ParseQueryString(new Uri(new Uri(Origin), link).Query);

        TestLog.Act("its button pressed twice: both posts past the link's checks before either writes");
        _writesAtOnce.Arm();
        var answers = await SubmitFormTwiceAtOnceAsync(CreateClient(), link, PageLinks.EmailRevert,
            ("id", query["id"]), ("token", query["token"]), ("newPassword", NewPassword));

        TestLog.Assert("one gave the address back; the other is the page of a link that does not work");
        await ShouldBeOneDoneTheOtherSpentAsync(answers);
        (await PostLoginAsync(CreateClient(), email, NewPassword)).StatusCode.Should().Be(HttpStatusCode.Redirect);
    }

    [Test]
    public async Task TheLinkToThePreviousAddress_ShouldGiveItBack_WithANewPassword_EndingEveryOtherSignIn()
    {
        TestLog.Arrange("a player whose address someone signed in as them changed");
        var (taker, email, _) = await SignedInAsync("victim");
        var stolen = UniqueEmail("stolen");
        var link = await ChangeAsync(taker, email, stolen);

        TestLog.Act("the owner of the previous address opens the link, not signed in, and sets a new password");
        var opened = await CreateClient().GetAsync(link);
        var given = await RevertAsync(CreateClient(), link, NewPassword);

        TestLog.Assert("the page asked first; then the previous address signs in with the new password, the new one not at all");
        opened.StatusCode.Should().Be(HttpStatusCode.OK, await opened.Content.ReadAsStringAsync());
        given.StatusCode.Should().Be(HttpStatusCode.Redirect, await given.Content.ReadAsStringAsync());
        given.Headers.Location!.OriginalString.Should().StartWith("/login");
        (await PostLoginAsync(CreateClient(), email, NewPassword)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        (await PostLoginAsync(CreateClient(), stolen, Password)).StatusCode.Should().Be(HttpStatusCode.BadRequest);

        TestLog.Assert("the taker's browser is asked for a password again");
        (await taker.GetAsync(AuthorizationRequest(BffClient.User).Path)).Headers.Location!.AbsolutePath.Should().Be("/login");
    }

    [Test]
    public async Task GivingTheAddressBack_ShouldLiftEveryLockOfTheAccount()
    {
        TestLog.Arrange("a player whose address was changed, and its owner's network locked by wrong passwords to it");
        var (taker, email, _) = await SignedInAsync("revert-locked");
        var stolen = UniqueEmail("revert-locked-stolen");
        var link = await ChangeAsync(taker, email, stolen);
        const string ownersNetwork = "198.51.100.10";
        for (var attempt = 0; attempt < Auth.Lockout.MaxFailedAttempts; attempt++)
        {
            (await PostLoginAsync(CreateClient(ownersNetwork), stolen, "WrongPassword")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }

        TestLog.Act("the owner gives the address back by the link, with a new password");
        (await RevertAsync(CreateClient(), link, NewPassword)).StatusCode.Should().Be(HttpStatusCode.Redirect);

        TestLog.Assert("the owner's network signs in at once");
        (await PostLoginAsync(CreateClient(ownersNetwork), email, NewPassword)).StatusCode.Should().Be(HttpStatusCode.Redirect);
    }

    [Test]
    public async Task TheKeysAddedSinceTheChange_ShouldBeRemoved_TheEarlierOnesKept()
    {
        TestLog.Arrange("a player with a key, whose address was changed, and a key added after it");
        var (client, email, accountId) = await SignedInAsync("keys");
        using var own = new SoftwareAuthenticator();
        (await AddPasskeyAsync(client, email, own)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        var stolen = UniqueEmail("keys-stolen");
        var link = await ChangeAsync(client, email, stolen);
        _clock.Advance(Auth.PasskeyChangeEmailCooldown + TimeSpan.FromSeconds(1));
        using var takers = new SoftwareAuthenticator();
        (await AddPasskeyAsync(client, stolen, takers)).StatusCode.Should().Be(HttpStatusCode.Redirect);

        TestLog.Act("the address is given back");
        (await RevertAsync(CreateClient(), link, NewPassword)).StatusCode.Should().Be(HttpStatusCode.Redirect);

        TestLog.Assert("only the key from before the change is left");
        using var scope = Factory.Services.CreateScope();
        var keys = await scope.ServiceProvider.GetRequiredService<IAccountPasskeys>().ListAsync(accountId);
        keys.Select(key => key.Id).Should().Equal(Base64Url.EncodeToString(own.CredentialId));
    }

    [Test]
    public async Task TheLink_ShouldWorkOnce_AndStopTheLinkOfALaterChange_NeverAnEarlierOne()
    {
        TestLog.Arrange("a player whose address was changed twice: A to B, then B to C");
        var (client, first, _) = await SignedInAsync("twice");
        var second = UniqueEmail("twice-b");
        var earlier = await ChangeAsync(client, first, second);
        _clock.Advance(Auth.EmailChangeEmailCooldown + TimeSpan.FromSeconds(1));
        (await PostLoginAsync(client, second, Password)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        var later = await ChangeAsync(client, second, UniqueEmail("twice-c"));

        TestLog.Act("the link of the first change is used, then again; then the link of the second");
        var used = await RevertAsync(CreateClient(), earlier, NewPassword);
        var again = await CreateClient().GetAsync(earlier);
        var stopped = await CreateClient().GetAsync(later);

        TestLog.Assert("the first gives A back once; the second change's link no longer works");
        used.StatusCode.Should().Be(HttpStatusCode.Redirect);
        again.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        stopped.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await PostLoginAsync(CreateClient(), first, NewPassword)).StatusCode.Should().Be(HttpStatusCode.Redirect);
    }

    [Test]
    public async Task AForgedLink_ShouldNotWork_AndChangeNothing()
    {
        var (client, email, _) = await SignedInAsync("forged");
        var stolen = UniqueEmail("forged-new");
        var link = await ChangeAsync(client, email, stolen);
        var forged = link[..^4] + "AAAA";

        var response = await CreateClient().GetAsync(forged);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var page = await response.Content.ReadAsStringAsync();
        page.Should().Contain("This link does not work").And.Contain("give an email address back")
            .And.NotContain(PageLinks.ChangeEmail, "the page of an address taken away cannot be its new owner's");
        (await PostLoginAsync(CreateClient(), stolen, Password)).StatusCode.Should().Be(HttpStatusCode.Redirect);
    }

    [Test]
    public async Task APreviousAddressTakenSince_ShouldNotComeBack_AndChangeNothing()
    {
        var (client, email, _) = await SignedInAsync("retaken");
        var stolen = UniqueEmail("retaken-new");
        var link = await ChangeAsync(client, email, stolen);
        (await RegisterAsync(CreateClient(), email)).StatusCode.Should().Be(HttpStatusCode.Redirect);

        var response = await RevertAsync(CreateClient(), link, NewPassword);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await PostLoginAsync(CreateClient(), stolen, Password)).StatusCode.Should().Be(HttpStatusCode.Redirect);
    }

    [Test]
    public async Task ALaterChangesLink_ShouldLeaveTheEarlierOneWorking()
    {
        TestLog.Arrange("a player whose address was changed A to B, then B to C");
        var (client, first, _) = await SignedInAsync("earlier");
        var second = UniqueEmail("earlier-b");
        var earlier = await ChangeAsync(client, first, second);
        _clock.Advance(Auth.EmailChangeEmailCooldown + TimeSpan.FromSeconds(1));
        (await PostLoginAsync(client, second, Password)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        var later = await ChangeAsync(client, second, UniqueEmail("earlier-c"));

        TestLog.Act("the link of the second change gives B back; then the first change's link is used");
        (await RevertAsync(CreateClient(), later, NewPassword)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        var stillWorks = await RevertAsync(CreateClient(), earlier, "a-third-test-passphrase");

        TestLog.Assert("the first change's link still gives A back");
        stillWorks.StatusCode.Should().Be(HttpStatusCode.Redirect);
        (await PostLoginAsync(CreateClient(), first, "a-third-test-passphrase")).StatusCode.Should().Be(HttpStatusCode.Redirect);
    }

    [Test]
    public async Task AnExpiredLink_ShouldNotWork_AndChangeNothing()
    {
        TestLog.Arrange("a link a week and a second old, and — for the form's anti-forgery token — a page of this service");
        var (client, email, _) = await SignedInAsync("expired");
        var stolen = UniqueEmail("expired-new");
        var link = await ChangeAsync(client, email, stolen);
        _clock.Advance(Auth.EmailRevertLifetime + TimeSpan.FromSeconds(1));

        TestLog.Act("the link is opened, and its form posted anyway");
        var browser = CreateClient();
        var opened = await browser.GetAsync(link);
        var posted = await RevertAsync(browser, link, NewPassword, formOf: PageLinks.ForgotPassword);

        TestLog.Assert("neither works; the new address still signs in with its password");
        opened.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        posted.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await PostLoginAsync(CreateClient(), stolen, Password)).StatusCode.Should().Be(HttpStatusCode.Redirect);
    }

    [Test]
    public async Task OpeningTheLink_ShouldChangeNothing()
    {
        var (client, email, _) = await SignedInAsync("opened");
        var stolen = UniqueEmail("opened-new");
        var link = await ChangeAsync(client, email, stolen);

        (await CreateClient().GetAsync(link)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await CreateClient().GetAsync(link)).StatusCode.Should().Be(HttpStatusCode.OK);

        (await PostLoginAsync(CreateClient(), stolen, Password)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        (await RevertAsync(CreateClient(), link, NewPassword)).StatusCode.Should().Be(HttpStatusCode.Redirect);
    }

    [Test]
    public async Task TheWaysBackPastTheirLifetime_ShouldBeRemoved_UsedOrNot_AndAYoungerOneKept()
    {
        TestLog.Arrange("two changes — one link used, one not — then, a lifetime later, a third change");
        var (unusedClient, unusedEmail, _) = await SignedInAsync("aged-unused");
        var unused = RevertIdOf(await ChangeAsync(unusedClient, unusedEmail, UniqueEmail("aged-unused-new")));
        var (usedClient, usedEmail, _) = await SignedInAsync("aged-used");
        var usedLink = await ChangeAsync(usedClient, usedEmail, UniqueEmail("aged-used-new"));
        (await RevertAsync(CreateClient(), usedLink, NewPassword)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        _clock.Advance(Auth.EmailRevertLifetime + TimeSpan.FromMinutes(1));
        var (youngClient, youngEmail, _) = await SignedInAsync("aged-young");
        var young = RevertIdOf(await ChangeAsync(youngClient, youngEmail, UniqueEmail("aged-young-new")));

        TestLog.Act("the scheduler's job runs its command");
        using (var scope = Factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<ISender>().Send(new RemoveExpiredEmailRevertsCommand());
        }

        TestLog.Assert("both aged records are gone, the young one stays");
        (await FindRevertAsync(unused)).Should().BeNull();
        (await FindRevertAsync(RevertIdOf(usedLink))).Should().BeNull();
        (await FindRevertAsync(young)).Should().NotBeNull();
    }

    [Test]
    public async Task TheRemoval_ShouldReadItsIndex()
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        await SeedWaysBackAsync(db);

        await ListChecks.AssertIndexedAsync(
            db, EmailChangeRevertRepository.Expired(db, DateTime.UtcNow), "email_change_reverts", EmailChangeRevertConfiguration.ExpiryIndex);
    }

    [Test]
    public async Task TheLaterChanges_ShouldBeReadByTheirIndex()
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var (accountId, changedAtUtc) = await SeedWaysBackAsync(db);

        await ListChecks.AssertIndexedAsync(
            db, EmailChangeRevertRepository.Later(db, accountId, changedAtUtc), "email_change_reverts", EmailChangeRevertConfiguration.AccountChanges);
    }

    [Test]
    public void ALifetimeOfNoLength_ShouldStopTheStart_NamingItsKey()
    {
        using var service = Factory.WithWebHostBuilder(builder => builder.UseSetting("Auth:EmailRevertLifetime", "00:00:00"));

        var start = () => service.Server;

        start.Should().Throw<Exception>().Where(failure => failure.ToString().Contains("Auth:EmailRevertLifetime must be positive"));
    }

    private AuthOptions Auth => Factory.Services.GetRequiredService<IOptions<AuthOptions>>().Value;

    /// <summary>A confirmed player signed in here: the browser, the address and the account's id.</summary>
    private async Task<(HttpClient Client, string Email, Guid AccountId)> SignedInAsync(string prefix)
    {
        var client = CreateClient();
        var email = UniqueEmail(prefix);
        var accountId = await RegisterAndConfirmAsync(client, email);
        (await PostLoginAsync(client, email, Password)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        return (client, email, accountId);
    }

    /// <summary>Changes the address of the account <paramref name="client"/> is signed in with; returns the link given back.</summary>
    private async Task<string> ChangeAsync(HttpClient client, string from, string to)
    {
        (await ChangeEmailAsync(client, to)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        (await ConfirmEmailChangeAsync(client, (await QueuedEmailChangesAsync(to)).Single())).StatusCode.Should().Be(HttpStatusCode.Redirect);
        var notice = (await OutboxEventsAsync<EmailChangeNoticeRequestedEvent>()).Last(e => e.Email == from);
        return EmailRevertLink.For(string.Empty, notice);
    }

    /// <summary>
    /// Opens a link giving an address back as a browser would, then submits its page with a new password — or, for a link
    /// whose page has no form, posts its values with the anti-forgery token of the page <paramref name="formOf"/>.
    /// </summary>
    private static Task<HttpResponseMessage> RevertAsync(HttpClient client, string link, string newPassword, string? formOf = null)
    {
        var query = System.Web.HttpUtility.ParseQueryString(new Uri(new Uri(Origin), link).Query);
        return SubmitFormAsync(client, formOf ?? link, PageLinks.EmailRevert,
            ("id", query["id"]), ("token", query["token"]), ("newPassword", newPassword));
    }

    private static Guid RevertIdOf(string link) =>
        Guid.Parse(System.Web.HttpUtility.ParseQueryString(new Uri(new Uri(Origin), link).Query)["id"]!);

    private async Task<EmailChangeRevert?> FindRevertAsync(Guid id)
    {
        using var scope = Factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IEmailChangeRevertRepository>().GetByIdAsync(id);
    }

    /// <summary>
    /// Fills the table of the ways back as a live platform holds it — <paramref name="count"/> changes of as many accounts
    /// over the last week, none past its lifetime (the scheduler removes those within the hour) — vacuumed and analyzed;
    /// returns one account and a moment before its change.
    /// </summary>
    private static async Task<(Guid AccountId, DateTime ChangedBeforeUtc)> SeedWaysBackAsync(IdentityDbContext db, int count = 2000)
    {
        var now = DateTime.UtcNow;
        var lifetime = TimeSpan.FromDays(7);
        var step = lifetime / (count + 1);
        IdentityUser<Guid> last = null!;
        for (var i = 0; i < count; i++)
        {
            last = NewBareAccount("revert-seed");
            db.Users.Add(last);
            db.EmailChangeReverts.Add(EmailChangeRevert.Issue(last.Id, last.Email!, [], now - step * i, lifetime).Revert);
        }

        await db.SaveChangesAsync();
        foreach (var entity in new[] { typeof(EmailChangeRevert), typeof(IdentityUser<Guid>) })
        {
            // A table name cannot be a parameter; it comes from the model, not from input.
            var analyze = "VACUUM ANALYZE " + db.Model.FindEntityType(entity)!.GetTableName();
            await db.Database.ExecuteSqlRawAsync(analyze);
        }

        return (last.Id, now - lifetime);
    }
}
