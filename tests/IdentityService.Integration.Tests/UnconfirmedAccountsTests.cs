using System.Net;
using FluentAssertions;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;
using Platform.Shared.Testing;
using TurnBasedGame.IdentityService.Application.Abstractions;
using TurnBasedGame.IdentityService.Application.Auth;
using TurnBasedGame.IdentityService.Application.Commands.RemoveUnconfirmedAccounts;
using TurnBasedGame.IdentityService.Infrastructure.Data;
using TurnBasedGame.IdentityService.Infrastructure.Data.Configurations;
using TurnBasedGame.IdentityService.Infrastructure.Repositories;

namespace TurnBasedGame.IdentityService.Integration.Tests;

/// <summary>
/// An account whose address was never confirmed lives <c>Auth:UnconfirmedAccountLifetime</c>; then the scheduler's job
/// removes it with its player — its address and nickname free — and leaves a confirmed one and a younger one. The removal
/// reads its own partial index.
/// </summary>
[TestFixture]
public sealed class UnconfirmedAccountsTests : IdentityIntegrationTestBase
{
    /// <summary>The service's clock: a test moves it past the lifetime instead of waiting.</summary>
    private readonly FakeTimeProvider _clock = new(DateTimeOffset.UtcNow);

    protected override void ConfigureTestServices(IServiceCollection services) => services.AddSingleton<TimeProvider>(_clock);

    [Test]
    public async Task AnAccountNeverConfirmed_ShouldBeRemovedPastItsLifetime_FreeingItsAddressAndNickname()
    {
        TestLog.Arrange("an account never confirmed and a confirmed one, then — a lifetime later — a younger unconfirmed one");
        var expired = UniqueEmail("unconfirmed-expired");
        var nickname = $"gone{Guid.NewGuid():N}"[..20];
        (await RegisterAsync(CreateClient(), expired, nickname: nickname)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        var confirmed = UniqueEmail("unconfirmed-confirmed");
        await RegisterAndConfirmAsync(CreateClient(), confirmed);
        _clock.Advance(Factory.Services.GetRequiredService<IOptions<AuthOptions>>().Value.UnconfirmedAccountLifetime + TimeSpan.FromMinutes(1));
        var younger = UniqueEmail("unconfirmed-younger");
        (await RegisterAsync(CreateClient(), younger)).StatusCode.Should().Be(HttpStatusCode.Redirect);

        TestLog.Act("the scheduler's job runs its command");
        using (var scope = Factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<ISender>().Send(new RemoveUnconfirmedAccountsCommand());
        }

        TestLog.Assert("the expired account is gone, its address and nickname free; the other two stay");
        (await FindAsync(expired)).Should().BeNull();
        (await FindAsync(confirmed)).Should().NotBeNull();
        (await FindAsync(younger)).Should().NotBeNull();
        (await RegisterAsync(CreateClient(), expired, nickname: nickname)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        (await FindAsync(expired)).Should().NotBeNull("the address and the nickname take a new registration");
    }

    [Test]
    public async Task TheRemoval_ShouldReadItsPartialIndex()
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        await SeedLiveVolumeAsync(db, "unconfirmed-seed");

        await ListChecks.AssertIndexedAsync(
            db, PlayerProfileRepository.Unconfirmed(db, DateTime.UtcNow), "player_profiles", PlayerProfileConfiguration.UnconfirmedIndex);
    }

    private async Task<RegisteredAccount?> FindAsync(string email)
    {
        using var scope = Factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IAccountService>().FindAccountAsync(email);
    }
}
