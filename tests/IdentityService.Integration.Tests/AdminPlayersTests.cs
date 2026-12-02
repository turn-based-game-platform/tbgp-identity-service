using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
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

/// <summary>
/// The admin registry of the accounts (<c>GET /admin/accounts</c>): search by nickname, display name or e-mail, status,
/// order, and its indexes.
/// </summary>
[TestFixture]
public sealed class AdminPlayersTests : IdentityIntegrationTestBase
{
    private const string CyrillicDisplayName = "Иван Петров"; // a display name in Russian, on purpose — gitleaks:allow
    private const string CyrillicSearch = "Петр"; // a part of it, on purpose — gitleaks:allow

    [Test]
    public async Task Registry_ShouldFindAccountsByNicknameOrEmail_WithTheirStatus_DeactivatedOnesToo()
    {
        TestLog.Arrange("an admin; an active, a banned and a deactivated player whose nicknames share a tag");
        var admin = CreateClient();
        var adminToken = await RegisterConfirmAndGetTokenAsync(admin, UniqueEmail("registry-admin"), admin: true);
        var tag = Guid.NewGuid().ToString("N")[..8];
        var active = await RegisterPlayerAsync($"Act{tag}");
        var banned = await RegisterPlayerAsync($"Ban{tag}");
        var gone = await RegisterPlayerAsync($"Off{tag}");
        await admin.SendAsync(Bearer(HttpMethod.Post, $"/admin/accounts/{banned.Id}/ban", adminToken, new { reason = "Griefing" }));
        await admin.SendAsync(Bearer(HttpMethod.Post, $"/admin/accounts/{gone.Id}/deactivate", adminToken));

        TestLog.Act("the admin searches by the tag (in each order and status) and by the deactivated player's e-mail");
        var byNickname = await RegistryAsync(admin, adminToken, $"q={tag}&sort=nickname");
        var byNicknameDescending = await RegistryAsync(admin, adminToken, $"q={tag}&sort=-nickname");
        var deactivated = await RegistryAsync(admin, adminToken, $"q={tag}&status={PlayerStatus.Deactivated}");
        var stillActive = await RegistryAsync(admin, adminToken, $"q={tag}&status={PlayerStatus.Active}");
        var byEmail = await RegistryAsync(admin, adminToken, $"q={Uri.EscapeDataString(gone.Email)}");

        TestLog.Assert("all three found in the named order, each with its status, e-mail and moderation details");
        byNickname.TotalItems.Should().Be(3);
        byNickname.Items.Select(p => p.Nickname).Should().Equal($"Act{tag}", $"Ban{tag}", $"Off{tag}");
        byNicknameDescending.Items.Select(p => p.Nickname).Should().Equal($"Off{tag}", $"Ban{tag}", $"Act{tag}");
        var bannedRow = byNickname.Items.Single(p => p.Id == banned.Id);
        bannedRow.Status.Should().BeEquivalentTo(nameof(PlayerStatus.Banned));
        bannedRow.BanReason.Should().Be("Griefing");
        bannedRow.BannedByAdminId.Should().NotBeNull();
        var goneRow = byNickname.Items.Single(p => p.Id == gone.Id);
        goneRow.Status.Should().BeEquivalentTo(nameof(PlayerStatus.Deactivated));
        goneRow.DeactivatedAtUtc.Should().NotBeNull();
        goneRow.Email.Should().BeEquivalentTo(gone.Email);
        deactivated.Items.Should().ContainSingle().Which.Id.Should().Be(gone.Id);
        stillActive.Items.Should().ContainSingle().Which.Id.Should().Be(active.Id);
        byEmail.Items.Should().ContainSingle().Which.Id.Should().Be(gone.Id);
    }

    [Test]
    public async Task Registry_ShouldFindAnAccountByItsDisplayName_InAnyScript()
    {
        TestLog.Arrange("an admin, and a player whose display name is in Cyrillic");
        var admin = CreateClient();
        var adminToken = await RegisterConfirmAndGetTokenAsync(admin, UniqueEmail("registry-display-admin"), admin: true);
        var player = CreateClient();
        var email = UniqueEmail("registry-display");
        var playerId = await RegisterAndConfirmAsync(player, email);
        var playerToken = (await CompleteAuthorizationCodeFlowAsync(player, email)).access_token;
        (await player.SendAsync(Bearer(HttpMethod.Put, "/players/me/display-name", playerToken, new { displayName = CyrillicDisplayName })))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        TestLog.Act("the admin searches the registry by a part of the display name");
        var page = await RegistryAsync(admin, adminToken, $"q={Uri.EscapeDataString(CyrillicSearch)}");

        TestLog.Assert("the account is found — by the display name: neither its nickname nor its e-mail holds it");
        page.Items.Should().ContainSingle(p => p.Id == playerId).Which.DisplayName.Should().Be(CyrillicDisplayName);
    }

    [Test]
    public async Task Registry_ShouldShowAnUnconfirmedAccountAsPending_UntilItsEmailIsConfirmed()
    {
        TestLog.Arrange("an admin; an account registered under a tagged nickname, not confirmed yet");
        var admin = CreateClient();
        var adminToken = await RegisterConfirmAndGetTokenAsync(admin, UniqueEmail("pending-admin"), admin: true);
        var tag = Guid.NewGuid().ToString("N")[..8];
        var email = UniqueEmail("pending");
        var newcomer = CreateClient();
        await RegisterAsync(newcomer, email, nickname: $"New{tag}");

        TestLog.Act("the admin lists it — by the tag, and by each status");
        var row = (await RegistryAsync(admin, adminToken, $"q={tag}")).Items.Single();
        var pending = await RegistryAsync(admin, adminToken, $"q={tag}&status={PlayerStatus.Pending}");
        var active = await RegistryAsync(admin, adminToken, $"q={tag}&status={PlayerStatus.Active}");

        TestLog.Assert("pending, and only under its status");
        row.Status.Should().Be(nameof(PlayerStatus.Pending));
        row.EmailConfirmed.Should().BeFalse();
        pending.Items.Should().ContainSingle().Which.Id.Should().Be(row.Id);
        active.Items.Should().BeEmpty();

        TestLog.Act("the account confirms its e-mail");
        await newcomer.GetAsync((await QueuedConfirmationEmailsAsync(email)).Single().Link);

        TestLog.Assert("active now");
        var confirmed = (await RegistryAsync(admin, adminToken, $"q={tag}&status={PlayerStatus.Active}")).Items.Should().ContainSingle().Which;
        confirmed.Status.Should().Be(nameof(PlayerStatus.Active));
        confirmed.EmailConfirmed.Should().BeTrue();
    }

    [Test]
    public async Task BanReason_InAnyScript_ShouldComeBackAsWritten()
    {
        // Free text is stored and shown in any script (only nicknames are Latin): the database is UTF-8, and nothing on
        // the way cuts a character in two.
        TestLog.Arrange("an admin and a player");
        var admin = CreateClient();
        var adminToken = await RegisterConfirmAndGetTokenAsync(admin, UniqueEmail("utf8-admin"), admin: true);
        var tag = Guid.NewGuid().ToString("N")[..8];
        var player = await RegisterPlayerAsync($"Utf{tag}");
        const string reason = "Griefing 🙂👍🏽 — 漢字かな한글 — Привет, ñandú, عربى"; // every script on purpose — gitleaks:allow

        TestLog.Act("the admin bans the player with a reason in several scripts, and reads the registry");
        (await admin.SendAsync(Bearer(HttpMethod.Post, $"/admin/accounts/{player.Id}/ban", adminToken, new { reason })))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        var row = (await RegistryAsync(admin, adminToken, $"q={tag}")).Items.Single();

        TestLog.Assert("the reason comes back character for character");
        row.BanReason.Should().Be(reason);
    }

    [Test]
    public async Task Registry_ShouldRefuseABadPageSortOrSearch_UnderItsField()
    {
        var admin = CreateClient();
        var adminToken = await RegisterConfirmAndGetTokenAsync(admin, UniqueEmail("registry-bad"), admin: true);

        (await ErrorAsync(admin, adminToken, "page=0")).Field.Should().Be("page");
        (await ErrorAsync(admin, adminToken, "sort=email")).Should().Be(("sort", "Validation.SortNotAllowed"));
        (await ErrorAsync(admin, adminToken, "q=ab")).Field.Should().Be("q");
        (await ErrorAsync(admin, adminToken, "status=active")).Should().Be(("status", "Request.InvalidValue"));
        (await ErrorAsync(admin, adminToken, "status=1")).Should().Be(("status", "Request.InvalidValue"));
    }

    [Test]
    public async Task Registry_ShouldBeReadByPage_DownToItsDeepestRow()
    {
        // The database would walk every row before a deep page only to throw them away: a search, a filter or a sort
        // reaches further.
        var admin = CreateClient();
        var adminToken = await RegisterConfirmAndGetTokenAsync(admin, UniqueEmail("registry-deep"), admin: true);
        const int pageSize = ListLimits.MaxLimit;
        const int deepestPage = ListLimits.MaxOffsetRows / pageSize;

        (await admin.SendAsync(Bearer(HttpMethod.Get, $"/admin/accounts?page={deepestPage}&pageSize={pageSize}", adminToken)))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        (await ErrorAsync(admin, adminToken, $"page={deepestPage + 1}&pageSize={pageSize}"))
            .Should().Be(("page", ListErrorCodes.PageTooDeep));
    }

    [Test]
    public async Task RegistryQueries_ShouldBeServedByTheirNamedIndexes()
    {
        // "No sequential scan" alone would pass a walk of the whole primary key: each query names the index it reads.
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        await SeedLiveVolumeAsync(db, "registry-seed");

        var orders = new Dictionary<string, string>
        {
            ["-registeredAt"] = PlayerProfileConfiguration.RegisteredIndex,
            ["registeredAt"] = PlayerProfileConfiguration.RegisteredIndex,
            ["nickname"] = PlayerProfileConfiguration.NicknameIndex,
            ["-nickname"] = PlayerProfileConfiguration.NicknameIndex
        };
        foreach (var (sort, index) in orders)
        {
            await ListChecks.AssertIndexedAsync(db, Page(db, null, null, sort), "player_profiles", index);
            foreach (var status in new[] { PlayerStatus.Active, PlayerStatus.Pending, PlayerStatus.Banned, PlayerStatus.Deactivated })
            {
                await ListChecks.AssertIndexedAsync(db, Page(db, null, status, sort), "player_profiles");
            }
        }

        // A search matches the nickname, the display name or the e-mail — three queries joined by UNION, each read by its
        // own trigram index.
        var search = Page(db, "abc", null, null);
        var plan = await ListChecks.AssertIndexedAsync(db, search, "player_profiles", PlayerProfileConfiguration.NicknameSearchIndex);
        await ListChecks.AssertIndexedAsync(db, search, "asp_net_users", IdentityDbContext.EmailSearchIndex);
        ListChecks.PlanUsesIndex(plan, PlayerProfileConfiguration.DisplayNameSearchIndex)
            .Should().BeTrue($"the display names are searched by their own index:{Environment.NewLine}{plan}");
    }

    private static IQueryable<PlayerProfile> Page(IdentityDbContext db, string? search, PlayerStatus? status, string? sort)
        => PlayerProfileLists.AccountRegistry(db, search, status)
            .ToOffsetQuery(PlayerProfileLists.Admin, new OffsetPageRequest(1, ListLimits.DefaultPageSize, sort));

    /// <summary>Registers and confirms a player under <paramref name="nickname"/>; returns its id and e-mail.</summary>
    private async Task<(Guid Id, string Email)> RegisterPlayerAsync(string nickname)
    {
        var email = UniqueEmail("registry");
        var id = await RegisterAndConfirmAsync(CreateClient(), email, nickname: nickname);
        return (id, email);
    }

    private static async Task<RegistryPage> RegistryAsync(HttpClient client, string token, string query)
    {
        var response = await client.SendAsync(Bearer(HttpMethod.Get, $"/admin/accounts?{query}", token));
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<RegistryPage>())!;
    }

    private static async Task<(string Field, string Code)> ErrorAsync(HttpClient client, string token, string query)
    {
        var response = await client.SendAsync(Bearer(HttpMethod.Get, $"/admin/accounts?{query}", token));
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var error = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors").EnumerateArray().Single();
        return (error.GetProperty("field").GetString()!, error.GetProperty("code").GetString()!);
    }

    private sealed record RegistryPage(List<RegistryRow> Items, long TotalItems);

    private sealed record RegistryRow(
        Guid Id, string? Email, bool EmailConfirmed, string Nickname, string? DisplayName, string Status, string? BanReason,
        Guid? BannedByAdminId, DateTime? DeactivatedAtUtc);
}
