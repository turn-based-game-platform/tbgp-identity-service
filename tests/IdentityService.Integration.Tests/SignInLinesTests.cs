using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Options;
using NUnit.Framework;
using Platform.Shared.Testing;
using TurnBasedGame.IdentityService.Application.Auth;
using TurnBasedGame.IdentityService.Domain.Entities;
using TurnBasedGame.IdentityService.Infrastructure.Data;

namespace TurnBasedGame.IdentityService.Integration.Tests;

/// <summary>
/// The sign-in's security lines: every refusal is a line saying why, naming the account it was for — none for an address
/// no account holds, which the line never carries. A refused proof — a wrong password, a password while its pair is
/// locked, an address no account holds — a pair locked, and an account whose access was taken away trying to get in — by
/// its password, an app's authorization or a refresh — are Warnings; an account not confirmed yet is Information. Each
/// test connects from networks of its own.
/// </summary>
[TestFixture]
public sealed class SignInLinesTests : IdentityIntegrationTestBase
{
    private const string WrongPassword = "not-the-right-passphrase";

    private static int _lastNetwork;

    // The test host logs Warning and above; an account not confirmed yet is Information, so this provider takes them all.
    protected override void ConfigureTestServices(IServiceCollection services) =>
        services.AddLogging(logging => logging.AddFakeLogging().AddFilter<FakeLoggerProvider>(null, LogLevel.Information));

    [Test]
    public async Task AWrongPassword_ShouldBeAWarningNamingTheAccount()
    {
        var email = UniqueEmail("lines-wrong");
        var accountId = await RegisterAndConfirmAsync(CreateClient(NextNetwork()), email);

        await PostLoginAsync(CreateClient(NextNetwork()), email, WrongPassword);

        Lines("PasswordWrong", accountId).Should().ContainSingle().Which.Level.Should().Be(LogLevel.Warning);
    }

    [Test]
    public async Task ASignInNamingNoAccount_ShouldBeAWarning_WithoutTheAddress()
    {
        var email = UniqueEmail("lines-nobody");
        var before = Logs().Count(line => line.Id.Name == "SignInNamedNoAccount");

        await PostLoginAsync(CreateClient(NextNetwork()), email, WrongPassword);

        var lines = Logs().Where(line => line.Id.Name == "SignInNamedNoAccount").ToList();
        lines.Should().HaveCount(before + 1);
        lines[^1].Level.Should().Be(LogLevel.Warning);
        Logs().Should().NotContain(line => line.Message.Contains(email)
            || line.StructuredState != null && line.StructuredState.Any(p => p.Value != null && p.Value.Contains(email)));
    }

    [Test]
    public async Task ARowOfWrongPasswords_ShouldLockThePair_TheLockAWarning()
    {
        TestLog.Arrange("a player");
        var email = UniqueEmail("lines-locked");
        var accountId = await RegisterAndConfirmAsync(CreateClient(NextNetwork()), email);
        var network = CreateClient(NextNetwork());

        TestLog.Act("the rule's row of wrong passwords from one network, then the right one");
        var row = Factory.Services.GetRequiredService<IOptions<AuthOptions>>().Value.Lockout.MaxFailedAttempts;
        for (var attempt = 0; attempt < row; attempt++)
        {
            await PostLoginAsync(network, email, WrongPassword);
        }

        await PostLoginAsync(network, email, Password);

        TestLog.Assert("the row's last locked the pair — a Warning naming the account; the right password after it one of its own");
        Lines("PasswordWrong", accountId).Should().HaveCount(row);
        Lines("PairLocked", accountId).Should().ContainSingle().Which.Level.Should().Be(LogLevel.Warning);
        Lines("PasswordWhileLocked", accountId).Should().ContainSingle().Which.Level.Should().Be(LogLevel.Warning);
    }

    [Test]
    public async Task ABannedAccount_ShouldBeAWarningNamingIt_AtEachWayIn()
    {
        TestLog.Arrange("a player signed in here and through the player app, then banned");
        var browser = CreateClient(NextNetwork());
        var email = UniqueEmail("lines-banned");
        var accountId = await RegisterAndConfirmAsync(browser, email);
        var tokens = await CompleteAuthorizationCodeFlowAsync(browser, email);
        await ChangeProfileAsync(accountId, (profile, adminId) => profile.Ban(adminId, "Griefing", DateTime.UtcNow));

        TestLog.Act("its password signs in; its sign-in here authorizes the app; the app refreshes its token");
        await PostLoginAsync(CreateClient(NextNetwork()), email, Password);
        await browser.GetAsync(AuthorizationRequest(BffClient.User).Path);
        await RefreshAsync(browser, tokens.refresh_token!);

        TestLog.Assert("a Warning naming the account at each way in");
        Lines("BannedAccountRefused", accountId).Should().HaveCount(3).And.OnlyContain(line => line.Level == LogLevel.Warning);
    }

    [Test]
    public async Task ADeactivatedAccountsSignIn_ShouldBeAWarningNamingIt()
    {
        var email = UniqueEmail("lines-closed");
        var accountId = await RegisterAndConfirmAsync(CreateClient(NextNetwork()), email);
        await ChangeProfileAsync(accountId, (profile, _) => profile.Deactivate(DateTime.UtcNow));

        await PostLoginAsync(CreateClient(NextNetwork()), email, Password);

        Lines("DeactivatedAccountRefused", accountId).Should().ContainSingle().Which.Level.Should().Be(LogLevel.Warning);
    }

    [Test]
    public async Task ASignInBeforeTheAddressIsConfirmed_ShouldBeALineNamingTheAccount_AtInformation()
    {
        var email = UniqueEmail("lines-unconfirmed");
        await RegisterAsync(CreateClient(NextNetwork()), email);
        var accountId = await AccountIdAsync(email);

        await PostLoginAsync(CreateClient(NextNetwork()), email, Password);

        Lines("UnconfirmedAccountRefused", accountId).Should().ContainSingle().Which.Level.Should().Be(LogLevel.Information);
    }

    private IReadOnlyList<FakeLogRecord> Logs() => Factory.Services.GetFakeLogCollector().GetSnapshot();

    /// <summary>The lines of that name about that account (its <c>TargetUserId</c>).</summary>
    private List<FakeLogRecord> Lines(string name, Guid accountId) =>
        [.. Logs().Where(line => line.Id.Name == name
            && line.StructuredState != null
            && line.StructuredState.Contains(new KeyValuePair<string, string?>("TargetUserId", accountId.ToString())))];

    /// <summary>Changes the account's player straight in the database, an admin account at hand (a ban names one).</summary>
    private async Task ChangeProfileAsync(Guid accountId, Action<PlayerProfile, Guid> change)
    {
        var adminId = await CreateBareAccountAsync("lines-admin");
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        change(db.PlayerProfiles.Single(profile => profile.Id == accountId), adminId);
        await db.SaveChangesAsync();
    }

    private static string NextNetwork() => $"198.51.100.{Interlocked.Increment(ref _lastNetwork)}";
}
