using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using NUnit.Framework;
using Platform.Shared.Testing;

namespace TurnBasedGame.IdentityService.Integration.Tests;

/// <summary>
/// HTTP-level tests for the player and admin endpoints (through the real app via
/// <see cref="IdentityIntegrationTestBase"/>). These supersede the former MediatR-only
/// profile scenario tests: they cover the same business behavior AND the transport seam
/// (authentication 401, admin scope 403, ownership 404) that in-process handler tests cannot.
/// </summary>
[TestFixture]
public sealed class PlayerEndpointsTests : IdentityIntegrationTestBase
{
    [Test]
    public async Task GetMyProfile_AfterRegister_ReturnsProfile()
    {
        var client = CreateClient();
        var email = UniqueEmail("me");
        var name = UniqueDisplayName("alice");
        await RegisterAndConfirmAsync(client, email, displayName: name);
        var token = await CompleteAuthorizationCodeFlowAsync(client, email);

        var profile = await GetMeAsync(token.access_token);

        profile.Should().NotBeNull();
        profile!.DisplayName.Should().Be(name);
        profile.IsBanned.Should().BeFalse();
        profile.IsAdmin.Should().BeFalse();
    }

    [Test]
    public async Task AdminBadge_ShouldFollowTheRole_AsOfTheLastSignIn()
    {
        TestLog.Arrange("an admin who has signed in (through the player app), and a player looking at the profile");
        var adminClient = CreateClient();
        var adminEmail = UniqueEmail("badge-admin");
        var adminUserId = await RegisterAndConfirmAsync(adminClient, adminEmail);
        await AssignAdminRoleAsync(adminUserId);
        var adminToken = await CompleteAuthorizationCodeFlowAsync(adminClient, adminEmail);
        var adminProfileId = await GetProfileIdByUserIdAsync(adminUserId);
        var viewerToken = await RegisterConfirmAndGetTokenAsync(CreateClient(), UniqueEmail("badge-viewer"));

        TestLog.Act("the player and the admin read the admin's profile");
        var seenByPlayer = await GetByIdAsync(CreateClient(), viewerToken, adminProfileId);
        var seenBySelf = await GetMeAsync(adminToken.access_token);

        TestLog.Assert("the badge shows for both");
        seenByPlayer!.IsAdmin.Should().BeTrue();
        seenBySelf!.IsAdmin.Should().BeTrue();

        TestLog.Act("the admin role is taken away and the account signs in again");
        await RemoveAdminRoleAsync(adminUserId);
        await CompleteAuthorizationCodeFlowAsync(CreateClient(), adminEmail);

        TestLog.Assert("the badge is gone — the cached profile was evicted");
        (await GetByIdAsync(CreateClient(), viewerToken, adminProfileId))!.IsAdmin.Should().BeFalse();
    }

    [Test]
    public async Task GetMyProfile_Anonymous_Returns401()
    {
        var client = CreateClient();
        var response = await client.GetAsync("/players/me");
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task GetPlayerById_Unknown_Returns404()
    {
        var client = CreateClient();
        var token = await RegisterConfirmAndGetTokenAsync(client, UniqueEmail("viewer"));

        var response = await client.SendAsync(Bearer(HttpMethod.Get, $"/players/{Guid.NewGuid()}", token));
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Test]
    public async Task UpdateDisplayName_Persists()
    {
        var client = CreateClient();
        var token = await RegisterConfirmAndGetTokenAsync(client, UniqueEmail("rename"));

        var update = await client.SendAsync(
            Bearer(HttpMethod.Put, "/players/me/display-name", token, new { displayName = "NewName" }));
        update.StatusCode.Should().Be(HttpStatusCode.OK);

        var profile = await GetMeAsync(token);
        profile!.DisplayName.Should().Be("NewName");
    }

    [Test]
    public async Task UpdateDisplayName_Empty_Returns400()
    {
        var client = CreateClient();
        var token = await RegisterConfirmAndGetTokenAsync(client, UniqueEmail("rename-bad"));

        var response = await client.SendAsync(
            Bearer(HttpMethod.Put, "/players/me/display-name", token, new { displayName = "" }));

        // Caught by UpdateDisplayNameCommandValidator (FluentValidation) → ValidationException → 400,
        // the input-validation path; the domain DisplayNameEmpty (422) is defense-in-depth behind it.
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Test]
    public async Task DisplayName_ShouldBeOnePlayersWhateverItsCase()
    {
        TestLog.Arrange("two players; the first takes a name");
        var name = $"Alice-{Guid.NewGuid():N}"[..20];
        var client = CreateClient();
        var firstToken = await RegisterConfirmAndGetTokenAsync(client, UniqueEmail("name-first"));
        var secondToken = await RegisterConfirmAndGetTokenAsync(CreateClient(), UniqueEmail("name-second"));
        (await RenameAsync(client, firstToken, name)).StatusCode.Should().Be(HttpStatusCode.OK);

        TestLog.Act("the second player asks for the same name in another case");
        var taken = await RenameAsync(client, secondToken, name.ToLowerInvariant());

        TestLog.Assert("refused as taken");
        taken.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await taken.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errorCode").GetString()
            .Should().Be("PlayerProfile.DisplayNameTaken");

        TestLog.Act("the first player changes the case of their own name");
        var own = await RenameAsync(client, firstToken, name.ToUpperInvariant());

        TestLog.Assert("the name is still theirs, as they now write it");
        own.StatusCode.Should().Be(HttpStatusCode.OK);
        (await GetMeAsync(firstToken))!.DisplayName.Should().Be(name.ToUpperInvariant());
    }

    [Test]
    public async Task AnUnconfirmedAccount_ShouldNotExistForPlayers_UntilItsEmailIsConfirmed()
    {
        TestLog.Arrange("a player, and an account registered but not confirmed yet");
        var viewer = CreateClient();
        var token = await RegisterConfirmAndGetTokenAsync(viewer, UniqueEmail("visible-viewer"));
        var email = UniqueEmail("visible-pending");
        var name = UniqueDisplayName("pending");
        var newcomer = CreateClient();
        (await RegisterAsync(newcomer, email, displayName: name)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        var confirmation = (await QueuedConfirmationEmailsAsync(email)).Single();
        var profileId = await GetProfileIdByUserIdAsync(confirmation.UserId);

        TestLog.Act("the player looks for it by id, by account and in the picker");
        TestLog.Assert("it is nowhere — as an unknown id");
        (await viewer.SendAsync(Bearer(HttpMethod.Get, $"/players/{profileId}", token))).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await ByIdsAsync(viewer, token, confirmation.UserId)).Should().BeEmpty();
        (await PickerAsync(viewer, token, name)).Should().BeEmpty();

        TestLog.Act("the account confirms its e-mail");
        (await newcomer.GetAsync(confirmation.Link)).StatusCode.Should().Be(HttpStatusCode.Redirect);

        TestLog.Assert("it is everywhere at once (the earlier misses were not cached)");
        (await GetByIdAsync(viewer, token, profileId))!.DisplayName.Should().Be(name);
        (await ByIdsAsync(viewer, token, confirmation.UserId)).Should().ContainSingle().Which.Id.Should().Be(profileId);
        (await PickerAsync(viewer, token, name)).Should().ContainSingle().Which.Id.Should().Be(profileId);
    }

    [Test]
    public async Task GetPlayersByIds_ResolvesProfiles()
    {
        var client = CreateClient();
        var email = UniqueEmail("resolve");
        var name = UniqueDisplayName("resolvable");
        var userId = await RegisterAndConfirmAsync(client, email, displayName: name);
        var token = await CompleteAuthorizationCodeFlowAsync(client, email);

        var response = await client.SendAsync(
            Bearer(HttpMethod.Get, $"/players/by-ids?userIds={userId}", token.access_token));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var list = await response.Content.ReadFromJsonAsync<List<PlayerDto>>();
        list.Should().ContainSingle(p => p.UserId == userId && p.DisplayName == name);
    }

    [Test]
    public async Task GetPlayersByIds_UnknownId_ReturnsEmptyList()
    {
        var client = CreateClient();
        var token = await RegisterConfirmAndGetTokenAsync(client, UniqueEmail("resolve-empty"));

        var response = await client.SendAsync(
            Bearer(HttpMethod.Get, $"/players/by-ids?userIds={Guid.NewGuid()}", token));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var list = await response.Content.ReadFromJsonAsync<List<PlayerDto>>();
        list.Should().BeEmpty();
    }

    [Test]
    public async Task Ban_ThenUnban_TogglesFlags()
    {
        var adminClient = CreateClient();
        var adminToken = await RegisterConfirmAndGetTokenAsync(adminClient, UniqueEmail("admin"), admin: true);

        var victimClient = CreateClient();
        var victimUserId = await RegisterAndConfirmAsync(victimClient, UniqueEmail("victim"));
        var victimProfileId = await GetProfileIdByUserIdAsync(victimUserId);

        var ban = await adminClient.SendAsync(
            Bearer(HttpMethod.Post, $"/admin/players/{victimProfileId}/ban", adminToken, new { reason = "Griefing" }));
        ban.StatusCode.Should().Be(HttpStatusCode.OK);

        var banned = await GetByIdAsync(adminClient, adminToken, victimProfileId);
        banned!.IsBanned.Should().BeTrue();

        var unban = await adminClient.SendAsync(
            Bearer(HttpMethod.Post, $"/admin/players/{victimProfileId}/unban", adminToken));
        unban.StatusCode.Should().Be(HttpStatusCode.OK);

        var unbanned = await GetByIdAsync(adminClient, adminToken, victimProfileId);
        unbanned!.IsBanned.Should().BeFalse();
    }

    [Test]
    public async Task PublicProfile_ShouldNotTellWhyOrWhenAPlayerWasBanned()
    {
        TestLog.Arrange("a banned player, and another player");
        var adminClient = CreateClient();
        var adminToken = await RegisterConfirmAndGetTokenAsync(adminClient, UniqueEmail("admin-private"), admin: true);
        var victimUserId = await RegisterAndConfirmAsync(CreateClient(), UniqueEmail("victim-private"));
        var victimProfileId = await GetProfileIdByUserIdAsync(victimUserId);
        await adminClient.SendAsync(
            Bearer(HttpMethod.Post, $"/admin/players/{victimProfileId}/ban", adminToken, new { reason = "Griefing" }));
        var viewerClient = CreateClient();
        var viewerToken = await RegisterConfirmAndGetTokenAsync(viewerClient, UniqueEmail("viewer-private"));

        TestLog.Act("the other player reads the banned player's profile, alone and by ids");
        var byId = await viewerClient.SendAsync(Bearer(HttpMethod.Get, $"/players/{victimProfileId}", viewerToken));
        var byIds = await viewerClient.SendAsync(Bearer(HttpMethod.Get, $"/players/by-ids?userIds={victimUserId}", viewerToken));

        TestLog.Assert("the ban shows, its reason and time do not");
        foreach (var profile in new[]
                 {
                     await byId.Content.ReadFromJsonAsync<JsonElement>(),
                     (await byIds.Content.ReadFromJsonAsync<JsonElement>()).EnumerateArray().Single()
                 })
        {
            profile.GetProperty("isBanned").GetBoolean().Should().BeTrue();
            profile.TryGetProperty("banReason", out _).Should().BeFalse();
            profile.TryGetProperty("bannedAtUtc", out _).Should().BeFalse();
        }
    }

    [Test]
    public async Task GetPlayersByIds_ShouldResolveAtMostAHundredIds()
    {
        var client = CreateClient();
        var token = await RegisterConfirmAndGetTokenAsync(client, UniqueEmail("resolve-many"));
        string Query(int count) => "/players/by-ids?" + string.Join('&', Enumerable.Range(0, count).Select(_ => $"userIds={Guid.NewGuid()}"));

        var hundred = await client.SendAsync(Bearer(HttpMethod.Get, Query(100), token));
        var hundredAndOne = await client.SendAsync(Bearer(HttpMethod.Get, Query(101), token));

        hundred.StatusCode.Should().Be(HttpStatusCode.OK);
        hundredAndOne.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var error = (await hundredAndOne.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors").EnumerateArray().Single();
        error.GetProperty("field").GetString().Should().Be("userIds");
        error.GetProperty("code").GetString().Should().Be("Validation.LessThanOrEqual");
    }

    [Test]
    public async Task Ban_AsNonAdmin_Returns403()
    {
        var client = CreateClient();
        var token = await RegisterConfirmAndGetTokenAsync(client, UniqueEmail("regular"));

        var response = await client.SendAsync(
            Bearer(HttpMethod.Post, $"/admin/players/{Guid.NewGuid()}/ban", token, new { reason = "x" }));
        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Test]
    public async Task Ban_Anonymous_Returns401()
    {
        var client = CreateClient();
        var response = await client.PostAsJsonAsync($"/admin/players/{Guid.NewGuid()}/ban", new { reason = "x" });
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task AdminPlayers_Paginates()
    {
        var adminClient = CreateClient();
        var adminToken = await RegisterConfirmAndGetTokenAsync(adminClient, UniqueEmail("admin-list"), admin: true);

        // Seed a few more players so a page can fill.
        for (var i = 0; i < 3; i++)
        {
            await RegisterAndConfirmAsync(CreateClient(), UniqueEmail($"seed{i}"));
        }

        var response = await adminClient.SendAsync(
            Bearer(HttpMethod.Get, "/admin/players?page=1&pageSize=2", adminToken));
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var page = await response.Content.ReadFromJsonAsync<PageDto>();
        page.Should().NotBeNull();
        page!.Items.Should().HaveCountLessThanOrEqualTo(2);
        page.PageSize.Should().Be(2);
        page.TotalItems.Should().BeGreaterThanOrEqualTo(4);
    }

    [Test]
    public async Task AdminPlayers_AsNonAdmin_Returns403()
    {
        var client = CreateClient();
        var token = await RegisterConfirmAndGetTokenAsync(client, UniqueEmail("not-admin"));

        var response = await client.SendAsync(Bearer(HttpMethod.Get, "/admin/players?page=1&pageSize=10", token));
        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Test]
    public async Task DeactivateSelf_HidesProfile_ThenAdminReactivates()
    {
        var selfClient = CreateClient();
        var email = UniqueEmail("leaver");
        var userId = await RegisterAndConfirmAsync(selfClient, email);
        var profileId = await GetProfileIdByUserIdAsync(userId);
        var selfToken = (await CompleteAuthorizationCodeFlowAsync(selfClient, email)).access_token;

        // Self-deactivation via DELETE /players/me.
        var deactivate = await selfClient.SendAsync(Bearer(HttpMethod.Delete, "/players/me", selfToken));
        deactivate.StatusCode.Should().Be(HttpStatusCode.NoContent);

        // The deactivated profile is now hidden from reads (query filter): admin GET → 404.
        var adminClient = CreateClient();
        var adminToken = await RegisterConfirmAndGetTokenAsync(adminClient, UniqueEmail("admin-react"), admin: true);
        var hidden = await adminClient.SendAsync(Bearer(HttpMethod.Get, $"/players/{profileId}", adminToken));
        hidden.StatusCode.Should().Be(HttpStatusCode.NotFound);

        // Admin reactivates → visible again.
        var reactivate = await adminClient.SendAsync(Bearer(HttpMethod.Post, $"/admin/players/{profileId}/reactivate", adminToken));
        reactivate.StatusCode.Should().Be(HttpStatusCode.OK);

        var visible = await adminClient.SendAsync(Bearer(HttpMethod.Get, $"/players/{profileId}", adminToken));
        visible.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Test]
    public async Task AdminDeactivate_HidesPlayer()
    {
        var adminClient = CreateClient();
        var adminToken = await RegisterConfirmAndGetTokenAsync(adminClient, UniqueEmail("admin-deact"), admin: true);

        var victimClient = CreateClient();
        var victimUserId = await RegisterAndConfirmAsync(victimClient, UniqueEmail("victim-deact"));
        var victimProfileId = await GetProfileIdByUserIdAsync(victimUserId);

        var deactivate = await adminClient.SendAsync(
            Bearer(HttpMethod.Post, $"/players/{victimProfileId}/deactivate", adminToken));
        deactivate.StatusCode.Should().Be(HttpStatusCode.OK);

        var hidden = await adminClient.SendAsync(Bearer(HttpMethod.Get, $"/players/{victimProfileId}", adminToken));
        hidden.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Test]
    public async Task Deactivate_AsNonAdmin_Returns403()
    {
        var client = CreateClient();
        var token = await RegisterConfirmAndGetTokenAsync(client, UniqueEmail("not-admin-deact"));

        var response = await client.SendAsync(
            Bearer(HttpMethod.Post, $"/players/{Guid.NewGuid()}/deactivate", token));
        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Test]
    public async Task Reactivate_AsNonAdmin_Returns403()
    {
        var client = CreateClient();
        var token = await RegisterConfirmAndGetTokenAsync(client, UniqueEmail("not-admin-react"));

        var response = await client.SendAsync(
            Bearer(HttpMethod.Post, $"/admin/players/{Guid.NewGuid()}/reactivate", token));
        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Test]
    public async Task DeactivateSelf_Anonymous_Returns401()
    {
        var client = CreateClient();
        var response = await client.DeleteAsync("/players/me");
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    private Task<PlayerDto?> GetMeAsync(string accessToken) => SendForProfileAsync(HttpMethod.Get, "/players/me", accessToken);

    private static Task<HttpResponseMessage> RenameAsync(HttpClient client, string accessToken, string displayName)
        => client.SendAsync(Bearer(HttpMethod.Put, "/players/me/display-name", accessToken, new { displayName }));

    private static async Task<List<PlayerDto>> ByIdsAsync(HttpClient client, string accessToken, Guid userId)
    {
        var response = await client.SendAsync(Bearer(HttpMethod.Get, $"/players/by-ids?userIds={userId}", accessToken));
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<List<PlayerDto>>())!;
    }

    private static async Task<List<PlayerDto>> PickerAsync(HttpClient client, string accessToken, string search)
    {
        var response = await client.SendAsync(Bearer(HttpMethod.Get, $"/players?q={Uri.EscapeDataString(search)}", accessToken));
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<PickerPage>())!.Items;
    }

    private sealed record PickerPage(List<PlayerDto> Items);

    private async Task<PlayerDto?> GetByIdAsync(HttpClient client, string accessToken, Guid profileId)
    {
        var response = await client.SendAsync(Bearer(HttpMethod.Get, $"/players/{profileId}", accessToken));
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return await response.Content.ReadFromJsonAsync<PlayerDto>();
    }

    private async Task<PlayerDto?> SendForProfileAsync(HttpMethod method, string path, string accessToken)
    {
        using var client = CreateClient();
        var response = await client.SendAsync(Bearer(method, path, accessToken));
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return await response.Content.ReadFromJsonAsync<PlayerDto>();
    }

    private sealed record PlayerDto(
        Guid Id, Guid UserId, string DisplayName, string? AvatarVersion,
        DateTime RegisteredAtUtc, bool IsBanned, bool IsAdmin);

    private sealed record PageDto(
        List<PlayerDto> Items, int Page, int PageSize, int TotalItems, int TotalPages, bool HasPrevious, bool HasNext);
}
