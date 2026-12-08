using System.Data.Common;
using System.Net;
using FluentAssertions;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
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
/// removes it with its player — its address and nickname free — and leaves a confirmed one and a younger one, one
/// confirmed while the removal runs among them. The removal reads its own partial index.
/// </summary>
[TestFixture]
public sealed class UnconfirmedAccountsTests : IdentityIntegrationTestBase
{
    /// <summary>The service's clock: a test moves it past the lifetime instead of waiting.</summary>
    private readonly FakeTimeProvider _clock = new(DateTimeOffset.UtcNow);

    private readonly BeforeThePlayersDelete _beforeTheDelete = new();

    protected override void ConfigureTestServices(IServiceCollection services)
    {
        services.AddSingleton<TimeProvider>(_clock);
        services.ConfigureDbContext<IdentityDbContext>(options => options.AddInterceptors(_beforeTheDelete));
    }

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
    public async Task AnAccountConfirmedWhileTheRemovalRuns_ShouldStayWithItsPlayer()
    {
        TestLog.Arrange("an account never confirmed, a lifetime old, its confirmation sent again — the link at hand");
        var email = UniqueEmail("unconfirmed-raced");
        (await RegisterAsync(CreateClient(), email)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        _clock.Advance(Factory.Services.GetRequiredService<IOptions<AuthOptions>>().Value.UnconfirmedAccountLifetime + TimeSpan.FromMinutes(1));
        var client = CreateClient();
        var resent = await SubmitFormAsync(client, "/register/sent", "/resend-confirmation", ("email", email));
        resent.StatusCode.Should().Be(HttpStatusCode.Redirect, await resent.Content.ReadAsStringAsync());
        var confirmation = (await QueuedConfirmationEmailsAsync(email))[^1];
        _beforeTheDelete.Arm(async () =>
            (await client.GetAsync(confirmation.Link)).StatusCode.Should().Be(HttpStatusCode.Redirect));

        TestLog.Act("the scheduler's job runs its command; the link is opened after its read of the expired players, before its deletes");
        using (var scope = Factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<ISender>().Send(new RemoveUnconfirmedAccountsCommand());
        }

        TestLog.Assert("the account was confirmed inside the removal, and it stays with its player");
        _beforeTheDelete.Ran.Should().BeTrue("the account is confirmed between the removal's read and its deletes");
        (await FindAsync(email)).Should().NotBeNull();
        using var check = Factory.Services.CreateScope();
        var player = await check.ServiceProvider.GetRequiredService<IdentityDbContext>().PlayerProfiles
            .IgnoreQueryFilters().SingleOrDefaultAsync(p => p.Id == confirmation.UserId);
        player.Should().NotBeNull();
        player!.IsActivated.Should().BeTrue();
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

    /// <summary>
    /// Runs an armed action once, right before the removal deletes the players — after it read which ones expired.
    /// </summary>
    private sealed class BeforeThePlayersDelete : DbCommandInterceptor
    {
        private Func<Task>? _armed;

        public bool Ran { get; private set; }

        public void Arm(Func<Task> action)
        {
            _armed = action;
            Ran = false;
        }

        public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.StartsWith("DELETE FROM player_profiles", StringComparison.Ordinal)
                && Interlocked.Exchange(ref _armed, null) is { } action)
            {
                await action();
                Ran = true;
            }

            return result;
        }
    }
}
