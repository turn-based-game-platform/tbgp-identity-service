using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using NUnit.Framework;
using Platform.Shared.Testing;
using TurnBasedGame.Contracts.IdentityService;
using TurnBasedGame.IdentityService.Api.Operator;
using TurnBasedGame.IdentityService.Application.Abstractions;

namespace TurnBasedGame.IdentityService.Integration.Tests;

/// <summary>
/// The operator's command that gives an account back to a person who lost both its mailbox and its password — run on the
/// server in the service's container: it takes the account's id, asks the new address twice on the console (never on the
/// command line), then makes it the account's, confirmed, ends whatever the account was signed in with, removes its keys
/// and sends a link setting a new password to the new address. Nothing changes on a refusal.
/// </summary>
[TestFixture]
public sealed class AccountRecoveryTests : IdentityIntegrationTestBase
{
    protected override void ConfigureTestServices(IServiceCollection services) =>
        services.AddLogging(logging => logging.AddFakeLogging().AddFilter<FakeLoggerProvider>(null, LogLevel.Information));

    [Test]
    public async Task TheCommand_ShouldGiveTheAccountToTheNewAddress_ByALinkSettingANewPassword()
    {
        TestLog.Arrange("a player who lost the mailbox and the password");
        var lost = UniqueEmail("lost");
        var accountId = await RegisterAndConfirmAsync(CreateClient(), lost);
        var recovered = UniqueEmail("recovered");

        TestLog.Act("the operator runs the command, typing the new address twice");
        var (exitCode, console) = await RecoverAsync(accountId, recovered, recovered);

        TestLog.Assert("done, and the console does not repeat the address");
        exitCode.Should().Be(0, console);
        console.Should().NotContain(recovered);

        TestLog.Assert("a link setting a new password went to the new address; with it, the new address signs in, the old one not");
        var link = (await QueuedPasswordResetsAsync(recovered)).Should().ContainSingle().Subject;
        link.UserId.Should().Be(accountId);
        (await ResetPasswordAsync(CreateClient(), link.Link, NewPassword)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        (await PostLoginAsync(CreateClient(), recovered, NewPassword)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        (await PostLoginAsync(CreateClient(), lost, NewPassword)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Test]
    public async Task TheCommand_ShouldLiftEveryLockOfTheAccount()
    {
        TestLog.Arrange("a player whose network is locked by wrong passwords");
        var lost = UniqueEmail("lost-locked");
        var accountId = await RegisterAndConfirmAsync(CreateClient(), lost);
        const string network = "198.51.100.20";
        for (var attempt = 0; attempt < 5; attempt++)
        {
            (await PostLoginAsync(CreateClient(network), lost, "WrongPassword")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }

        TestLog.Act("the operator gives the account a new address");
        var recovered = UniqueEmail("recovered-locked");
        (await RecoverAsync(accountId, recovered, recovered)).ExitCode.Should().Be(0);

        TestLog.Assert("the password the person still has signs in from that network at once, by the new address");
        (await PostLoginAsync(CreateClient(network), recovered, Password)).StatusCode.Should().Be(HttpStatusCode.Redirect);
    }

    [Test]
    public async Task TheCommand_ShouldEndEverythingTheAccountWasSignedInWith_AndRemoveItsKeys()
    {
        TestLog.Arrange("a player signed in here in one browser, to the player app in another, with a passkey");
        var browser = CreateClient();
        var email = UniqueEmail("taken-over");
        var accountId = await RegisterAndConfirmAsync(browser, email);
        (await PostLoginAsync(browser, email, Password)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        using var device = new SoftwareAuthenticator();
        (await AddPasskeyAsync(browser, email, device)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        var tokens = await CompleteAuthorizationCodeFlowAsync(CreateClient(), email);

        TestLog.Act("the operator gives the account to a new address");
        var address = UniqueEmail("given-back");
        (await RecoverAsync(accountId, address, address)).ExitCode.Should().Be(0);

        TestLog.Assert("the browser is asked for the password, the refresh token refused, the change published, no key left");
        (await browser.GetAsync(AuthorizationRequest(BffClient.User).Path)).Headers.Location!.AbsolutePath.Should().Be("/login");
        var refreshed = await RefreshAsync(CreateClient(), tokens.refresh_token!);
        (await refreshed.Content.ReadFromJsonAsync<TokenErrorResponse>())!.error.Should().Be("invalid_grant");
        (await OutboxEventsAsync<AccountCredentialsChangedEvent>()).Should().Contain(e => e.AccountId == accountId);
        using var scope = Factory.Services.CreateScope();
        (await scope.ServiceProvider.GetRequiredService<IAccountPasskeys>().ListAsync(accountId)).Should().BeEmpty();

        TestLog.Assert("the recovery is a Warning of the log, naming the account by its id alone");
        var line = Factory.Services.GetFakeLogCollector().GetSnapshot().Should()
            .ContainSingle(record => record.Id.Name == "AccountRecovered").Subject;
        line.Level.Should().Be(LogLevel.Warning);
        line.Message.Should().Contain(accountId.ToString()).And.NotContain(address);
    }

    [Test]
    public async Task AnAddressAnotherAccountHolds_ShouldBeRefused_AndChangeNothing()
    {
        var email = UniqueEmail("keeps");
        var accountId = await RegisterAndConfirmAsync(CreateClient(), email);
        var taken = UniqueEmail("holder");
        await RegisterAndConfirmAsync(CreateClient(), taken);

        var (exitCode, _) = await RecoverAsync(accountId, taken, taken);

        exitCode.Should().Be(1);
        (await PostLoginAsync(CreateClient(), email, Password)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        (await QueuedPasswordResetsAsync(taken)).Should().BeEmpty();
    }

    [Test]
    public async Task TwoAddressesThatDiffer_ShouldChangeNothing()
    {
        var email = UniqueEmail("mistyped");
        var accountId = await RegisterAndConfirmAsync(CreateClient(), email);

        var (exitCode, _) = await RecoverAsync(accountId, UniqueEmail("first"), UniqueEmail("second"));

        exitCode.Should().Be(1);
        (await PostLoginAsync(CreateClient(), email, Password)).StatusCode.Should().Be(HttpStatusCode.Redirect);
    }

    [Test]
    public async Task AnAccountThatIsNotThere_ShouldBeRefused()
    {
        var address = UniqueEmail("nobody");

        var (exitCode, _) = await RecoverAsync(Guid.CreateVersion7(), address, address);

        exitCode.Should().Be(1);
        (await QueuedPasswordResetsAsync(address)).Should().BeEmpty();
    }

    [TestCase(null)]
    [TestCase("not-an-id")]
    public async Task WithoutAnAccountsId_TheCommandShouldSayHowToRunIt(string? accountId)
    {
        using var console = new StringWriter();
        string[] args = accountId is null ? [RecoverAccountCommandLine.Flag] : [RecoverAccountCommandLine.Flag, accountId];

        var exitCode = await RecoverAccountCommandLine.RunAsync(args, Factory.Services, new StringReader(string.Empty), console);

        exitCode.Should().Be(2);
        console.ToString().Should().Contain($"{RecoverAccountCommandLine.Flag} <account id>");
    }

    private const string NewPassword = "another-test-passphrase";

    /// <summary>Runs the command for the account, the two answers typed on its console; returns its exit code and output.</summary>
    private async Task<(int ExitCode, string Console)> RecoverAsync(Guid accountId, string address, string again)
    {
        using var console = new StringWriter();
        var exitCode = await RecoverAccountCommandLine.RunAsync(
            [RecoverAccountCommandLine.Flag, accountId.ToString()], Factory.Services, new StringReader($"{address}\n{again}\n"), console);
        return (exitCode, console.ToString());
    }
}
