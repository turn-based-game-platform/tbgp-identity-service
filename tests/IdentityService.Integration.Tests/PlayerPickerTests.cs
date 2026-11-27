using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using Platform.Shared.Infrastructure.Persistence;
using Platform.Shared.Kernel.Paging;
using Platform.Shared.Testing;
using TurnBasedGame.IdentityService.Domain.Entities;
using TurnBasedGame.IdentityService.Infrastructure.Data;
using TurnBasedGame.IdentityService.Infrastructure.Data.Configurations;
using TurnBasedGame.IdentityService.Infrastructure.Repositories;

namespace TurnBasedGame.IdentityService.Integration.Tests;

/// <summary>The player picker (<c>GET /players</c>): a cursor feed of players to find and invite — search, order,
/// the exclusion of banned and deactivated players, and its indexes.</summary>
[TestFixture]
public sealed class PlayerPickerTests : IdentityIntegrationTestBase
{
    [Test]
    public async Task Picker_ShouldFindPlayersByName_WithoutBannedOrDeactivatedOnes()
    {
        TestLog.Arrange("an admin; two active players, a banned and a deactivated one whose names share a tag");
        var admin = CreateClient();
        var adminToken = await RegisterConfirmAndGetTokenAsync(admin, UniqueEmail("picker-admin"), admin: true);
        var tag = Guid.NewGuid().ToString("N")[..8];
        var aaa = await RegisterPlayerAsync($"Aaa{tag}");
        var bbb = await RegisterPlayerAsync($"Bbb{tag}");
        var banned = await RegisterPlayerAsync($"Ban{tag}");
        var gone = await RegisterPlayerAsync($"Off{tag}");
        await admin.SendAsync(Bearer(HttpMethod.Post, $"/admin/players/{banned}/ban", adminToken, new { reason = "Griefing" }));
        await admin.SendAsync(Bearer(HttpMethod.Post, $"/players/{gone}/deactivate", adminToken));

        TestLog.Act("search the picker by the tag, ascending and descending by name");
        var ascending = await PageAsync(admin, adminToken, $"q={tag}&sort=displayName");
        var descending = await PageAsync(admin, adminToken, $"q={tag}&sort=-displayName");

        TestLog.Assert("only the active players, in the named order; the banned and the deactivated are not there");
        ascending.Items.Select(p => p.DisplayName).Should().Equal($"Aaa{tag}", $"Bbb{tag}");
        descending.Items.Select(p => p.DisplayName).Should().Equal($"Bbb{tag}", $"Aaa{tag}");
        ascending.Items.Select(p => p.Id).Should().Equal(aaa, bbb);
        ascending.Items.Select(p => p.Id).Should().NotContain(banned).And.NotContain(gone);
    }

    [Test]
    public async Task Picker_ShouldWalkEveryActivePlayerOnce_InNameOrder_WhilePlayersRegister()
    {
        TestLog.Arrange("a caller and seven players whose names share a tag");
        var caller = CreateClient();
        var token = await RegisterConfirmAndGetTokenAsync(caller, UniqueEmail("picker-walk"));
        var tag = Guid.NewGuid().ToString("N")[..8];
        var seeded = new List<Guid>();
        for (var i = 0; i < 7; i++)
        {
            seeded.Add(await RegisterPlayerAsync($"{tag}-{i:D2}"));
        }

        TestLog.Act("walk the picker by name, three per page, registering one more player after each page");
        var walked = await ListChecks.WalkAsync(
            cursor => PageAsync(caller, token, $"q={tag}&limit=3&sort=displayName" + Continue(cursor)),
            player => player.Id,
            betweenPages: () => RegisterPlayerAsync($"{tag}-z{Guid.NewGuid():N}"));

        TestLog.Assert("every player that existed is read once, all in name order");
        walked.Select(p => p.Id).Should().Contain(seeded);
        walked.Select(p => p.DisplayName.ToUpperInvariant()).Should().BeInAscendingOrder(StringComparer.Ordinal);
    }

    [Test]
    public async Task Picker_ShouldOrderNamesWhateverTheirCase()
    {
        TestLog.Arrange("three players whose names differ in case after a shared tag");
        var caller = CreateClient();
        var token = await RegisterConfirmAndGetTokenAsync(caller, UniqueEmail("picker-case"));
        var tag = Guid.NewGuid().ToString("N")[..8];
        foreach (var letter in new[] { "B", "a", "C" })
        {
            await RegisterPlayerAsync($"{tag}-{letter}");
        }

        TestLog.Act("search the picker by the tag");
        var page = await PageAsync(caller, token, $"q={tag}&sort=displayName");

        TestLog.Assert("a before B before C — not the capitals first, as a byte order of the names as typed would put them");
        page.Items.Select(p => p.DisplayName).Should().Equal($"{tag}-a", $"{tag}-B", $"{tag}-C");
    }

    [Test]
    public async Task PickerQueries_ShouldBeServedByThePickersPartialIndexes()
    {
        // The partial indexes hold only the players the picker shows; the full ones (the registry's) would read past
        // every hidden account too, and "no sequential scan" alone would not tell them apart. With a handful of rows any
        // index is cheapest, so the table holds what a live one would — a couple of thousand players — vacuumed and
        // analyzed as autovacuum keeps it (a trigram index takes new rows into a pending list until a vacuum).
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        for (var i = 0; i < 2000; i++)
        {
            var player = PlayerProfile.Create(Guid.CreateVersion7(), $"seed-{i:D5}", DateTime.UtcNow);
            player.Activate();
            db.PlayerProfiles.Add(player);
        }

        await db.SaveChangesAsync();
        var analyze = "VACUUM ANALYZE " + db.Model.FindEntityType(typeof(PlayerProfile))!.GetTableName();
        await db.Database.ExecuteSqlRawAsync(analyze);

        await ListChecks.AssertIndexedAsync(db, Page(db, "abc", "displayName"), "player_profiles", PlayerProfileConfiguration.PickerSearchIndex);
        foreach (var sort in new[] { "displayName", "-displayName" })
        {
            await ListChecks.AssertIndexedAsync(db, Page(db, null, sort), "player_profiles", PlayerProfileConfiguration.PickerIndex);
        }
    }

    [Test]
    public async Task Picker_ShouldRefuseABadLimitSortSearchOrCursor_UnderItsField()
    {
        var caller = CreateClient();
        var token = await RegisterConfirmAndGetTokenAsync(caller, UniqueEmail("picker-bad"));

        (await ErrorAsync(caller, token, "limit=0")).Field.Should().Be("limit");
        (await ErrorAsync(caller, token, "sort=registeredAt")).Should().Be(("sort", ListErrorCodes.SortNotAllowed));
        (await ErrorAsync(caller, token, "q=ab")).Field.Should().Be("q");

        // A cursor of another order is not this list's: it is refused under the parameter it was sent in.
        var foreign = new PageCursor("registeredAt,id", [JsonSerializer.SerializeToElement(DateTime.UtcNow)], Guid.NewGuid()).Encode();
        (await ErrorAsync(caller, token, $"after={Uri.EscapeDataString(foreign)}")).Should().Be(("after", ListErrorCodes.InvalidCursor));
    }

    private static string Continue(string? cursor) => cursor is null ? string.Empty : $"&after={Uri.EscapeDataString(cursor)}";

    private static IQueryable<PlayerProfile> Page(IdentityDbContext db, string? search, string? sort)
        => PlayerProfileLists.PickerFeed(db, search)
            .ToCursorQuery(PlayerProfileLists.Picker, new CursorPageRequest(ListLimits.DefaultLimit, Sort: sort));

    private async Task<Guid> RegisterPlayerAsync(string displayName)
    {
        var userId = await RegisterAndConfirmAsync(CreateClient(), UniqueEmail("picker"), displayName: displayName);
        return await GetProfileIdByUserIdAsync(userId);
    }

    private static async Task<CursorPage<PickerRow>> PageAsync(HttpClient client, string token, string query)
    {
        var response = await client.SendAsync(Bearer(HttpMethod.Get, $"/players?{query}", token));
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<CursorPage<PickerRow>>())!;
    }

    private static async Task<(string Field, string Code)> ErrorAsync(HttpClient client, string token, string query)
    {
        var response = await client.SendAsync(Bearer(HttpMethod.Get, $"/players?{query}", token));
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var error = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors").EnumerateArray().Single();
        return (error.GetProperty("field").GetString()!, error.GetProperty("code").GetString()!);
    }

    private sealed record PickerRow(Guid Id, string DisplayName, bool IsBanned, bool IsAdmin);
}
