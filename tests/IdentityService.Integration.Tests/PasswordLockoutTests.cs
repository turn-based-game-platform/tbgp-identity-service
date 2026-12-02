using System.Net;
using FluentAssertions;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;
using Platform.Shared.Testing;
using TurnBasedGame.IdentityService.Application.Auth;
using TurnBasedGame.IdentityService.Application.Commands.ForgetPasswordLockouts;
using TurnBasedGame.IdentityService.Domain.Errors;
using TurnBasedGame.IdentityService.Infrastructure.Data;
using TurnBasedGame.IdentityService.Infrastructure.Data.Configurations;
using TurnBasedGame.IdentityService.Infrastructure.Repositories;

namespace TurnBasedGame.IdentityService.Integration.Tests;

/// <summary>
/// Wrong passwords lock the pair of an account and a client network — an IPv4 address, an IPv6 /64 — never the account:
/// a row of them locks the pair, each next lock of the pair twice as long, and a locked pair is answered as a wrong password;
/// the sign-in, the password change and the e-mail change count alike. The right password forgets the pair's wrong ones, and
/// the scheduler forgets a pair a while after its last one. Each test's clients connect from networks of their own.
/// </summary>
[TestFixture]
public sealed class PasswordLockoutTests : IdentityIntegrationTestBase
{
    private const string Table = "password_lockouts";
    private const string WrongPassword = "not-the-right-passphrase";
    private const string NewPassword = "another-test-passphrase";
    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);

    private static int _lastNetwork;

    /// <summary>The service's clock: a test moves it past a lock instead of waiting.</summary>
    private readonly FakeTimeProvider _clock = new(DateTimeOffset.UtcNow);

    protected override void ConfigureTestServices(IServiceCollection services) => services.AddSingleton<TimeProvider>(_clock);

    private LockoutLimit Lockout => Factory.Services.GetRequiredService<IOptions<AuthOptions>>().Value.Lockout;

    [Test]
    public async Task ARowOfWrongPasswords_ShouldLockThePair_AnsweredAsAWrongPassword()
    {
        TestLog.Arrange("a player, and the rule's row of wrong passwords from one network");
        var email = await PlayerAsync("lock-pair");
        var network = CreateClient(NextNetwork());
        await FailAsync(network, email, Lockout.MaxFailedAttempts);

        TestLog.Act("the right password from that network");
        var response = await PostLoginAsync(network, email, Password);

        TestLog.Assert("refused exactly as a wrong password is");
        await ShouldBeAWrongPasswordAsync(response);
    }

    [Test]
    public async Task AStrangersWrongPasswords_ShouldNotLockTheOwner_OnTheirOwnNetwork()
    {
        TestLog.Arrange("a player, and a stranger's row of wrong passwords from another network");
        var email = await PlayerAsync("lock-stranger");
        var stranger = CreateClient(NextNetwork());
        await FailAsync(stranger, email, Lockout.MaxFailedAttempts);

        TestLog.Act("the owner signs in from their network; the stranger tries the right password");
        var owner = await PostLoginAsync(CreateClient(NextNetwork()), email, Password);
        var strangerAgain = await PostLoginAsync(stranger, email, Password);

        TestLog.Assert("the owner is in; the stranger's network stays locked out");
        owner.StatusCode.Should().Be(HttpStatusCode.Redirect, await owner.Content.ReadAsStringAsync());
        await ShouldBeAWrongPasswordAsync(strangerAgain);
    }

    [Test]
    public async Task AnIPv6Network_ShouldBeOnePair_WhateverAddressItTakes()
    {
        TestLog.Arrange("a player, and one wrong password from each of several addresses of one /64");
        var email = await PlayerAsync("lock-ipv6");
        var group = Interlocked.Increment(ref _lastNetwork).ToString("x", System.Globalization.CultureInfo.InvariantCulture);
        for (var address = 1; address <= Lockout.MaxFailedAttempts; address++)
        {
            await FailAsync(CreateClient($"2001:db8:{group}:a::{address:x}"), email, 1);
        }

        TestLog.Act("the right password from another address of that /64, and from the next /64");
        var sameNetwork = await PostLoginAsync(CreateClient($"2001:db8:{group}:a::ffff"), email, Password);
        var nextNetwork = await PostLoginAsync(CreateClient($"2001:db8:{group}:b::1"), email, Password);

        TestLog.Assert("the /64 is locked as one; the next one is not");
        await ShouldBeAWrongPasswordAsync(sameNetwork);
        nextNetwork.StatusCode.Should().Be(HttpStatusCode.Redirect, await nextNetwork.Content.ReadAsStringAsync());
    }

    [Test]
    public async Task EachNextLockOfAPair_ShouldLastTwiceAsLong()
    {
        TestLog.Arrange("a pair locked once, then — the lock over — a second row of wrong passwords");
        var email = await PlayerAsync("lock-doubled");
        var network = CreateClient(NextNetwork());
        await FailAsync(network, email, Lockout.MaxFailedAttempts);
        _clock.Advance(Lockout.Duration - Second);
        await ShouldBeAWrongPasswordAsync(await PostLoginAsync(network, email, Password));
        _clock.Advance(Second + Second);
        await FailAsync(network, email, Lockout.MaxFailedAttempts);

        TestLog.Act("the right password a second before twice the first lock is over, and a second after");
        _clock.Advance((2 * Lockout.Duration) - Second);
        var stillLocked = await PostLoginAsync(network, email, Password);
        _clock.Advance(Second + Second);
        var over = await PostLoginAsync(network, email, Password);

        TestLog.Assert("the second lock lasted twice the first");
        await ShouldBeAWrongPasswordAsync(stillLocked);
        over.StatusCode.Should().Be(HttpStatusCode.Redirect, await over.Content.ReadAsStringAsync());
    }

    [Test]
    public async Task APair_ShouldBeForgotten_AWhileAfterItsLastWrongPassword()
    {
        TestLog.Arrange("one pair a row short of a lock, then — the time to forget it later — another one");
        var forgotten = await PlayerAsync("lock-forgotten");
        var forgottensNetwork = CreateClient(NextNetwork());
        await FailAsync(forgottensNetwork, forgotten, Lockout.MaxFailedAttempts - 1);
        _clock.Advance(Lockout.ForgetAfter + TimeSpan.FromMinutes(1));
        var kept = await PlayerAsync("lock-kept");
        var keptsNetwork = CreateClient(NextNetwork());
        await FailAsync(keptsNetwork, kept, Lockout.MaxFailedAttempts - 1);

        TestLog.Act("the scheduler's job runs its command; then one more wrong password for each pair");
        using (var scope = Factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<ISender>().Send(new ForgetPasswordLockoutsCommand());
        }

        await FailAsync(forgottensNetwork, forgotten, 1);
        await FailAsync(keptsNetwork, kept, 1);

        TestLog.Assert("the old pair counted one wrong password only; the young one completed its row");
        var afterForgetting = await PostLoginAsync(forgottensNetwork, forgotten, Password);
        afterForgetting.StatusCode.Should().Be(HttpStatusCode.Redirect, await afterForgetting.Content.ReadAsStringAsync());
        await ShouldBeAWrongPasswordAsync(await PostLoginAsync(keptsNetwork, kept, Password));
    }

    [Test]
    public async Task TheRightPassword_ShouldForgetThePairsWrongOnes()
    {
        TestLog.Arrange("a pair a row short of a lock, then the right password");
        var email = await PlayerAsync("lock-forgiven");
        var network = CreateClient(NextNetwork());
        await FailAsync(network, email, Lockout.MaxFailedAttempts - 1);
        (await PostLoginAsync(network, email, Password)).StatusCode.Should().Be(HttpStatusCode.Redirect);

        TestLog.Act("again a row short of a lock, and the right password");
        await FailAsync(network, email, Lockout.MaxFailedAttempts - 1);
        var response = await PostLoginAsync(network, email, Password);

        TestLog.Assert("signed in: the wrong ones before the right one no longer counted");
        response.StatusCode.Should().Be(HttpStatusCode.Redirect, await response.Content.ReadAsStringAsync());
    }

    [Test]
    public async Task APasswordChange_ShouldCountForItsPair_AsTheSignInDoes()
    {
        TestLog.Arrange("a player signed in here on one network");
        var address = NextNetwork();
        var browser = CreateClient(address);
        var email = UniqueEmail("lock-change");
        await RegisterAndConfirmAsync(browser, email);
        (await PostLoginAsync(browser, email, Password)).StatusCode.Should().Be(HttpStatusCode.Redirect);

        TestLog.Act("a row of wrong current passwords on the password page, then the right one");
        for (var attempt = 0; attempt < Lockout.MaxFailedAttempts; attempt++)
        {
            (await ChangePasswordAsync(browser, WrongPassword, NewPassword)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }

        var change = await ChangePasswordAsync(browser, Password, NewPassword);

        TestLog.Assert("the pair is locked — the change and the sign-in from that network refused; another network signs in");
        var page = await change.Content.ReadAsStringAsync();
        change.StatusCode.Should().Be(HttpStatusCode.BadRequest, page);
        page.Should().Contain(DomainErrors.Account.CurrentPasswordWrong().Message);
        await ShouldBeAWrongPasswordAsync(await PostLoginAsync(CreateClient(address), email, Password));
        (await PostLoginAsync(CreateClient(NextNetwork()), email, Password)).StatusCode.Should().Be(HttpStatusCode.Redirect);
    }

    [Test]
    public async Task AnEmailChange_ShouldCountForItsPair_AsTheSignInDoes()
    {
        TestLog.Arrange("a player signed in here on one network");
        var address = NextNetwork();
        var browser = CreateClient(address);
        var email = UniqueEmail("lock-email");
        await RegisterAndConfirmAsync(browser, email);
        (await PostLoginAsync(browser, email, Password)).StatusCode.Should().Be(HttpStatusCode.Redirect);

        TestLog.Act("a row of wrong current passwords on the e-mail page, then the right one");
        for (var attempt = 0; attempt < Lockout.MaxFailedAttempts; attempt++)
        {
            (await ChangeEmailAsync(browser, UniqueEmail("lock-email-new"), WrongPassword)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }

        var change = await ChangeEmailAsync(browser, UniqueEmail("lock-email-new"));

        TestLog.Assert("the pair is locked — the change and the sign-in from that network refused; another network signs in");
        var page = await change.Content.ReadAsStringAsync();
        change.StatusCode.Should().Be(HttpStatusCode.BadRequest, page);
        page.Should().Contain(DomainErrors.Account.CurrentPasswordWrong().Message);
        await ShouldBeAWrongPasswordAsync(await PostLoginAsync(CreateClient(address), email, Password));
        (await PostLoginAsync(CreateClient(NextNetwork()), email, Password)).StatusCode.Should().Be(HttpStatusCode.Redirect);
    }

    [Test]
    public async Task TheLockoutsQueries_ShouldBeServedByTheirNamedIndexes()
    {
        // The lookup of a sign-in, its held read, the account's pairs a reset lifts, and the scheduler's forgetting.
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var accountId = Guid.CreateVersion7();
        var network = NextNetwork();

        await ListChecks.AssertIndexedAsync(
            db, PasswordLockoutRepository.Pair(db, accountId, network), Table, PasswordLockoutConfiguration.PairIndex);
        await ListChecks.AssertIndexedAsync(
            db, PasswordLockoutRepository.ForUpdate(db, accountId, network), Table, PasswordLockoutConfiguration.PairIndex);
        await ListChecks.AssertIndexedAsync(
            db, PasswordLockoutRepository.OfAccount(db, accountId), Table, PasswordLockoutConfiguration.PairIndex);
        await ListChecks.AssertIndexedAsync(
            db, PasswordLockoutRepository.Forgotten(db, _clock.GetUtcNow().UtcDateTime), Table, PasswordLockoutConfiguration.LastFailureIndex);
    }

    [TestCase("Auth:Lockout:MaxFailedAttempts", "0", "Auth:Lockout:MaxFailedAttempts must be positive")]
    [TestCase("Auth:Lockout:Duration", "00:00:00", "Auth:Lockout:Duration must be positive")]
    [TestCase("Auth:Lockout:MaxDuration", "00:04:59", "Auth:Lockout:MaxDuration must be at least Auth:Lockout:Duration")]
    [TestCase("Auth:Lockout:ForgetAfter", "23:59:59", "Auth:Lockout:ForgetAfter must be at least Auth:Lockout:MaxDuration")]
    public void ALockoutSettingOutOfItsRule_ShouldStopTheStart_NamingIt(string key, string value, string named)
    {
        using var service = Factory.WithWebHostBuilder(builder => builder.UseSetting(key, value));

        var start = () => service.Server;

        start.Should().Throw<Exception>().Where(failure => failure.ToString().Contains(named));
    }

    /// <summary>A confirmed player, registered from a network of its own; its e-mail address.</summary>
    private async Task<string> PlayerAsync(string prefix)
    {
        var email = UniqueEmail(prefix);
        await RegisterAndConfirmAsync(CreateClient(NextNetwork()), email);
        return email;
    }

    private static async Task FailAsync(HttpClient client, string email, int times)
    {
        for (var attempt = 0; attempt < times; attempt++)
        {
            await ShouldBeAWrongPasswordAsync(await PostLoginAsync(client, email, WrongPassword));
        }
    }

    private static async Task ShouldBeAWrongPasswordAsync(HttpResponseMessage response)
    {
        var page = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest, page);
        page.Should().Contain(DomainErrors.Account.InvalidCredentials().Message);
    }

    private static string NextNetwork() => $"192.0.2.{Interlocked.Increment(ref _lastNetwork)}";
}
