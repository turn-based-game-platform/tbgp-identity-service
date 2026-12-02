using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using MassTransit.EntityFrameworkCoreIntegration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NUnit.Framework;
using Platform.Shared.Kernel.Serialization;
using Platform.Shared.Testing;
using TurnBasedGame.Contracts.IdentityService;
using TurnBasedGame.IdentityService.Domain.Entities;
using TurnBasedGame.IdentityService.Infrastructure.Data;

namespace TurnBasedGame.IdentityService.Integration.Tests;

/// <summary>
/// A player is one id — the account's, the subject of its tokens — wherever it is named: the profile and the events
/// about the player carry it. The database holds a profile to its account and a ban to the account that gave it.
/// </summary>
[TestFixture]
public sealed class OneIdentityTests : IdentityIntegrationTestBase
{
    [Test]
    public async Task AProfile_ShouldBeNamedByItsAccountsId()
    {
        var client = CreateClient();
        var token = await RegisterConfirmAndGetTokenAsync(client, UniqueEmail("one-id"));

        var me = await (await client.SendAsync(Bearer(HttpMethod.Get, "/players/me", token))).Content.ReadFromJsonAsync<JsonElement>();

        me.GetProperty("id").GetGuid().Should().Be(SubjectOf(token));
    }

    [Test]
    public async Task ABan_ShouldNameTheBannedAccount()
    {
        TestLog.Arrange("a player, signed in once, and an admin");
        var client = CreateClient();
        var playerToken = await RegisterConfirmAndGetTokenAsync(client, UniqueEmail("banned"));
        var adminToken = await RegisterConfirmAndGetTokenAsync(CreateClient(), UniqueEmail("banning-admin"), admin: true);
        var playerId = (await (await client.SendAsync(Bearer(HttpMethod.Get, "/players/me", playerToken)))
            .Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var reason = $"one id {Guid.CreateVersion7():N}";

        TestLog.Act("the admin bans the player by the id the profile shows");
        var ban = await client.SendAsync(Bearer(HttpMethod.Post, $"/admin/accounts/{playerId}/ban", adminToken, new { reason }));

        TestLog.Assert("the ban's event names the account — the subject the hub knows the player by");
        ban.StatusCode.Should().Be(HttpStatusCode.NoContent, await ban.Content.ReadAsStringAsync());
        (await BanEventAsync(reason)).PlayerId.Should().Be(SubjectOf(playerToken));
    }

    [Test]
    public async Task AProfileOfNoAccount_ShouldBeRefusedByTheDatabase()
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        db.PlayerProfiles.Add(PlayerProfile.Create(Guid.CreateVersion7(), UniqueNickname(), DateTime.UtcNow));

        await ShouldBeRefusedAsAnOrphanAsync(db);
    }

    [Test]
    public async Task ABanByNoAccount_ShouldBeRefusedByTheDatabase()
    {
        var accountId = await RegisterAndConfirmAsync(CreateClient(), UniqueEmail("banned-by-no-one"));
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var profile = await db.PlayerProfiles.SingleAsync(p => p.Id == accountId);
        profile.Ban(Guid.CreateVersion7(), "Spam", DateTime.UtcNow).IsSuccess.Should().BeTrue();

        await ShouldBeRefusedAsAnOrphanAsync(db);
    }

    private static Guid SubjectOf(string accessToken) => Guid.Parse(DecodeJwtPayload(accessToken).GetProperty("sub").GetString()!);

    /// <summary>The ban event of the given reason, as it waits in the outbox (no broker runs here).</summary>
    private async Task<UserBannedEvent> BanEventAsync(string reason)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var bodies = await db.Set<OutboxMessage>()
            .Where(m => m.MessageType.Contains(nameof(UserBannedEvent)))
            .Select(m => m.Body)
            .ToListAsync();

        var options = PlatformJson.CreateDefault();
        return bodies
            .Select(body => JsonDocument.Parse(body).RootElement.GetProperty("message").Deserialize<UserBannedEvent>(options)!)
            .Single(e => e.Reason == reason);
    }

    private static async Task ShouldBeRefusedAsAnOrphanAsync(IdentityDbContext db) =>
        (await FluentActions.Awaiting(() => db.SaveChangesAsync()).Should().ThrowAsync<DbUpdateException>())
            .Which.InnerException.Should().BeOfType<PostgresException>()
            .Which.SqlState.Should().Be(PostgresErrorCodes.ForeignKeyViolation);
}
