using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;
using Platform.Shared.Testing;
using TurnBasedGame.IdentityService.Infrastructure.Data;

namespace TurnBasedGame.IdentityService.Integration.Tests;

/// <summary>
/// A profile's time is the service's registered clock, whatever the machine's says: it is registered at the clock's
/// now, and a ban, its lifting and a deactivation are stamped at it.
/// </summary>
[TestFixture]
public sealed class ProfileClockTests : IdentityIntegrationTestBase
{
    // The machine's time in whole seconds, as the database keeps them; the clock moves only when a test moves it, and
    // the tokens it stamps stay valid by either clock.
    private static readonly DateTime Start = DateTime.UnixEpoch.AddSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds());

    private readonly FakeTimeProvider _clock = new(Start);

    protected override void ConfigureTestServices(IServiceCollection services) => services.AddSingleton<TimeProvider>(_clock);

    [Test]
    public async Task AProfile_ShouldKeepItsTimeByTheServicesClock()
    {
        TestLog.Arrange("an admin, and a player registered at the clock's now");
        var admin = CreateClient();
        var adminToken = await RegisterConfirmAndGetTokenAsync(admin, UniqueEmail("clock-admin"), admin: true);
        var name = UniqueDisplayName("clock");
        var profileId = await GetProfileIdByUserIdAsync(
            await RegisterAndConfirmAsync(CreateClient(), UniqueEmail("clock-player"), displayName: name));
        var registered = await RowAsync(admin, adminToken, name);

        TestLog.Act("a ban a minute later, its lifting a minute after it, a deactivation a minute after that");
        _clock.Advance(TimeSpan.FromMinutes(1));
        (await admin.SendAsync(Bearer(HttpMethod.Post, $"/admin/players/{profileId}/ban", adminToken, new { reason = "Griefing" })))
            .EnsureSuccessStatusCode();
        var banned = await RowAsync(admin, adminToken, name);
        _clock.Advance(TimeSpan.FromMinutes(1));
        (await admin.SendAsync(Bearer(HttpMethod.Post, $"/admin/players/{profileId}/unban", adminToken))).EnsureSuccessStatusCode();
        _clock.Advance(TimeSpan.FromMinutes(1));
        (await admin.SendAsync(Bearer(HttpMethod.Post, $"/players/{profileId}/deactivate", adminToken))).EnsureSuccessStatusCode();
        var deactivated = await RowAsync(admin, adminToken, name);

        TestLog.Assert("each moment is the clock's, not the machine's");
        registered.GetProperty("registeredAtUtc").GetDateTime().Should().Be(Start);
        banned.GetProperty("bannedAtUtc").GetDateTime().Should().Be(Start.AddMinutes(1));
        (await UnbannedAtAsync(profileId)).Should().Be(Start.AddMinutes(2));
        deactivated.GetProperty("deactivatedAtUtc").GetDateTime().Should().Be(Start.AddMinutes(3));
    }

    /// <summary>The player's row of the admin registry, found by the player's unique name.</summary>
    private static async Task<JsonElement> RowAsync(HttpClient admin, string adminToken, string name)
    {
        var response = await admin.SendAsync(Bearer(HttpMethod.Get, $"/admin/players?q={name}", adminToken));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("items").EnumerateArray().Single();
    }

    /// <summary>When the ban was lifted — moderation history no route shows yet.</summary>
    private async Task<DateTime?> UnbannedAtAsync(Guid profileId)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        return await db.PlayerProfiles.IgnoreQueryFilters().Where(p => p.Id == profileId).Select(p => p.UnbannedAtUtc).SingleAsync();
    }
}
