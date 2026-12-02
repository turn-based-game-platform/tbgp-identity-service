using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using NUnit.Framework;
using Platform.Shared.Testing;
using TurnBasedGame.IdentityService.Domain.Errors;

namespace TurnBasedGame.IdentityService.Integration.Tests;

/// <summary>
/// HTTP-level tests for the player and account endpoints (through the real app via
/// <see cref="IdentityIntegrationTestBase"/>). These supersede the former MediatR-only
/// profile scenario tests: they cover the same business behavior AND the transport seam
/// (authentication 401, admin scope 403, ownership 404) that in-process handler tests cannot.
/// A player and its account are named by one id throughout.
/// </summary>
[TestFixture]
public sealed class PlayerEndpointsTests : IdentityIntegrationTestBase
{
    [Test]
    public async Task GetMyProfile_AfterRegister_ReturnsProfile()
    {
        var client = CreateClient();
        var email = UniqueEmail("me");
        var nickname = UniqueNickname("alice");
        var accountId = await RegisterAndConfirmAsync(client, email, nickname: nickname);
        var token = await CompleteAuthorizationCodeFlowAsync(client, email);

        var profile = await GetMeAsync(token.access_token);

        profile.Should().NotBeNull();
        profile!.Id.Should().Be(accountId);
        profile.Nickname.Should().Be(nickname);
        profile.DisplayName.Should().BeNull("a display name is the player's own to give");
        profile.IsBanned.Should().BeFalse();
        profile.IsAdmin.Should().BeFalse();
    }

    [Test]
    public async Task AdminBadge_ShouldFollowTheRole_AsOfTheLastSignIn()
    {
        TestLog.Arrange("an admin who has signed in (through the player app), and a player looking at the profile");
        var adminClient = CreateClient();
        var adminEmail = UniqueEmail("badge-admin");
        var adminId = await RegisterAndConfirmAsync(adminClient, adminEmail);
        await AssignAdminRoleAsync(adminId);
        var adminToken = await CompleteAuthorizationCodeFlowAsync(adminClient, adminEmail);
        var viewerToken = await RegisterConfirmAndGetTokenAsync(CreateClient(), UniqueEmail("badge-viewer"));

        TestLog.Act("the player and the admin read the admin's profile");
        var seenByPlayer = await GetByIdAsync(CreateClient(), viewerToken, adminId);
        var seenBySelf = await GetMeAsync(adminToken.access_token);

        TestLog.Assert("the badge shows for both");
        seenByPlayer!.IsAdmin.Should().BeTrue();
        seenBySelf!.IsAdmin.Should().BeTrue();

        TestLog.Act("the admin role is taken away and the account signs in again");
        await RemoveAdminRoleAsync(adminId);
        await CompleteAuthorizationCodeFlowAsync(CreateClient(), adminEmail);

        TestLog.Assert("the badge is gone — the cached profile was evicted");
        (await GetByIdAsync(CreateClient(), viewerToken, adminId))!.IsAdmin.Should().BeFalse();
    }

    [Test]
    public async Task GetMyProfile_Anonymous_Returns401()
    {
        var client = CreateClient();
        var response = await client.GetAsync("/players/me");
        await response.ShouldBeProblemAsync(HttpStatusCode.Unauthorized, "General.Unauthorized");
    }

    [Test]
    public async Task GetPlayerById_Unknown_Returns404()
    {
        var client = CreateClient();
        var token = await RegisterConfirmAndGetTokenAsync(client, UniqueEmail("viewer"));

        var response = await client.SendAsync(Bearer(HttpMethod.Get, $"/players/{Guid.NewGuid()}", token));
        await response.ShouldBeProblemAsync(HttpStatusCode.NotFound, DomainErrors.PlayerProfile.NotFoundCode);
    }

    [Test]
    public async Task UpdateNickname_Persists()
    {
        var client = CreateClient();
        var token = await RegisterConfirmAndGetTokenAsync(client, UniqueEmail("rename"));
        var nickname = UniqueNickname("renamed");

        var update = await RenameAsync(client, token, nickname);
        update.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var profile = await GetMeAsync(token);
        profile!.Nickname.Should().Be(nickname);
    }

    [Test]
    public async Task UpdateNickname_Empty_Returns400()
    {
        var client = CreateClient();
        var token = await RegisterConfirmAndGetTokenAsync(client, UniqueEmail("rename-bad"));

        var response = await RenameAsync(client, token, "");

        // Caught by UpdateNicknameCommandValidator (FluentValidation) → ValidationException → 400,
        // the input-validation path; the domain NicknameEmpty (422) is defense-in-depth behind it.
        await response.ShouldBeProblemAsync(HttpStatusCode.BadRequest, "General.Validation");
    }

    [Test]
    public async Task Nickname_ShouldBeOnePlayersWhateverItsCase()
    {
        TestLog.Arrange("two players; the first takes a nickname");
        var nickname = $"Alice-{Guid.NewGuid():N}"[..20];
        var client = CreateClient();
        var firstToken = await RegisterConfirmAndGetTokenAsync(client, UniqueEmail("name-first"));
        var secondToken = await RegisterConfirmAndGetTokenAsync(CreateClient(), UniqueEmail("name-second"));
        (await RenameAsync(client, firstToken, nickname)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        TestLog.Act("the second player asks for the same nickname in another case");
        var taken = await RenameAsync(client, secondToken, nickname.ToLowerInvariant());

        TestLog.Assert("refused as taken, naming the nickname asked for");
        var problem = await taken.ShouldBeProblemAsync(HttpStatusCode.Conflict, "PlayerProfile.NicknameTaken");
        problem.GetProperty("params").GetProperty("nickname").GetString().Should().Be(nickname.ToLowerInvariant());

        TestLog.Act("the first player changes the case of their own nickname");
        var own = await RenameAsync(client, firstToken, nickname.ToUpperInvariant());

        TestLog.Assert("the nickname is still theirs, as they now write it");
        own.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await GetMeAsync(firstToken))!.Nickname.Should().Be(nickname.ToUpperInvariant());
    }

    [Test]
    public async Task AnUnconfirmedAccount_ShouldNotExistForPlayers_UntilItsEmailIsConfirmed()
    {
        TestLog.Arrange("a player, and an account registered but not confirmed yet");
        var viewer = CreateClient();
        var token = await RegisterConfirmAndGetTokenAsync(viewer, UniqueEmail("visible-viewer"));
        var email = UniqueEmail("visible-pending");
        var nickname = UniqueNickname("pending");
        var newcomer = CreateClient();
        (await RegisterAsync(newcomer, email, nickname: nickname)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        var confirmation = (await QueuedConfirmationEmailsAsync(email)).Single();
        var newcomerId = confirmation.UserId;

        TestLog.Act("the player looks for it by id, among ids and in the picker");
        TestLog.Assert("it is nowhere — as an unknown id");
        await (await viewer.SendAsync(Bearer(HttpMethod.Get, $"/players/{newcomerId}", token)))
            .ShouldBeProblemAsync(HttpStatusCode.NotFound, DomainErrors.PlayerProfile.NotFoundCode);
        (await ByIdsAsync(viewer, token, newcomerId)).Should().BeEmpty();
        (await PickerAsync(viewer, token, nickname)).Should().BeEmpty();

        TestLog.Act("the account confirms its e-mail");
        (await newcomer.GetAsync(confirmation.Link)).StatusCode.Should().Be(HttpStatusCode.Redirect);

        TestLog.Assert("it is everywhere at once (the earlier misses were not cached)");
        (await GetByIdAsync(viewer, token, newcomerId))!.Nickname.Should().Be(nickname);
        (await ByIdsAsync(viewer, token, newcomerId)).Should().ContainSingle().Which.Id.Should().Be(newcomerId);
        (await PickerAsync(viewer, token, nickname)).Should().ContainSingle().Which.Id.Should().Be(newcomerId);
    }

    [Test]
    public async Task GetPlayersByIds_ResolvesProfiles()
    {
        var client = CreateClient();
        var email = UniqueEmail("resolve");
        var nickname = UniqueNickname("resolvable");
        var id = await RegisterAndConfirmAsync(client, email, nickname: nickname);
        var token = await CompleteAuthorizationCodeFlowAsync(client, email);

        var response = await client.SendAsync(
            Bearer(HttpMethod.Get, $"/players/by-ids?ids={id}", token.access_token));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var list = await response.Content.ReadFromJsonAsync<List<PlayerDto>>();
        list.Should().ContainSingle(p => p.Id == id && p.Nickname == nickname);
    }

    [Test]
    public async Task GetPlayersByIds_UnknownId_ReturnsEmptyList()
    {
        var client = CreateClient();
        var token = await RegisterConfirmAndGetTokenAsync(client, UniqueEmail("resolve-empty"));

        var response = await client.SendAsync(
            Bearer(HttpMethod.Get, $"/players/by-ids?ids={Guid.NewGuid()}", token));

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
        var victimId = await RegisterAndConfirmAsync(victimClient, UniqueEmail("victim"));

        var ban = await adminClient.SendAsync(
            Bearer(HttpMethod.Post, $"/admin/accounts/{victimId}/ban", adminToken, new { reason = "Griefing" }));
        ban.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var banned = await GetByIdAsync(adminClient, adminToken, victimId);
        banned!.IsBanned.Should().BeTrue();

        var unban = await adminClient.SendAsync(
            Bearer(HttpMethod.Post, $"/admin/accounts/{victimId}/unban", adminToken));
        unban.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var unbanned = await GetByIdAsync(adminClient, adminToken, victimId);
        unbanned!.IsBanned.Should().BeFalse();
    }

    [Test]
    public async Task PublicProfile_ShouldNotTellWhyOrWhenAPlayerWasBanned()
    {
        TestLog.Arrange("a banned player, and another player");
        var adminClient = CreateClient();
        var adminToken = await RegisterConfirmAndGetTokenAsync(adminClient, UniqueEmail("admin-private"), admin: true);
        var victimId = await RegisterAndConfirmAsync(CreateClient(), UniqueEmail("victim-private"));
        await adminClient.SendAsync(
            Bearer(HttpMethod.Post, $"/admin/accounts/{victimId}/ban", adminToken, new { reason = "Griefing" }));
        var viewerClient = CreateClient();
        var viewerToken = await RegisterConfirmAndGetTokenAsync(viewerClient, UniqueEmail("viewer-private"));

        TestLog.Act("the other player reads the banned player's profile, alone and by ids");
        var byId = await viewerClient.SendAsync(Bearer(HttpMethod.Get, $"/players/{victimId}", viewerToken));
        var byIds = await viewerClient.SendAsync(Bearer(HttpMethod.Get, $"/players/by-ids?ids={victimId}", viewerToken));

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
        string Query(int count) => "/players/by-ids?" + string.Join('&', Enumerable.Range(0, count).Select(_ => $"ids={Guid.NewGuid()}"));

        var hundred = await client.SendAsync(Bearer(HttpMethod.Get, Query(100), token));
        var hundredAndOne = await client.SendAsync(Bearer(HttpMethod.Get, Query(101), token));

        hundred.StatusCode.Should().Be(HttpStatusCode.OK);
        await hundredAndOne.ShouldBeProblemAsync(HttpStatusCode.BadRequest, "General.Validation");
        var error = (await hundredAndOne.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors").EnumerateArray().Single();
        error.GetProperty("field").GetString().Should().Be("ids");
        error.GetProperty("code").GetString().Should().Be("Validation.LessThanOrEqual");
    }

    [Test]
    public async Task Ban_AsNonAdmin_Returns403()
    {
        var client = CreateClient();
        var token = await RegisterConfirmAndGetTokenAsync(client, UniqueEmail("regular"));

        var response = await client.SendAsync(
            Bearer(HttpMethod.Post, $"/admin/accounts/{Guid.NewGuid()}/ban", token, new { reason = "x" }));
        await response.ShouldBeProblemAsync(HttpStatusCode.Forbidden, "General.Forbidden");
    }

    [Test]
    public async Task Ban_Anonymous_Returns401()
    {
        var client = CreateClient();
        var response = await client.PostAsJsonAsync($"/admin/accounts/{Guid.NewGuid()}/ban", new { reason = "x" });
        await response.ShouldBeProblemAsync(HttpStatusCode.Unauthorized, "General.Unauthorized");
    }

    [Test]
    public async Task AccountRegistry_Paginates()
    {
        var adminClient = CreateClient();
        var adminToken = await RegisterConfirmAndGetTokenAsync(adminClient, UniqueEmail("admin-list"), admin: true);

        // Seed a few more players so a page can fill.
        for (var i = 0; i < 3; i++)
        {
            await RegisterAndConfirmAsync(CreateClient(), UniqueEmail($"seed{i}"));
        }

        var response = await adminClient.SendAsync(
            Bearer(HttpMethod.Get, "/admin/accounts?page=1&pageSize=2", adminToken));
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var page = await response.Content.ReadFromJsonAsync<PageDto>();
        page.Should().NotBeNull();
        page!.Items.Should().HaveCountLessThanOrEqualTo(2);
        page.PageSize.Should().Be(2);
        page.TotalItems.Should().BeGreaterThanOrEqualTo(4);
    }

    [Test]
    public async Task AccountRegistry_AsNonAdmin_Returns403()
    {
        var client = CreateClient();
        var token = await RegisterConfirmAndGetTokenAsync(client, UniqueEmail("not-admin"));

        var response = await client.SendAsync(Bearer(HttpMethod.Get, "/admin/accounts?page=1&pageSize=10", token));
        await response.ShouldBeProblemAsync(HttpStatusCode.Forbidden, "General.Forbidden");
    }

    [Test]
    public async Task DeactivateSelf_HidesProfile_ThenAdminReactivates()
    {
        var selfClient = CreateClient();
        var email = UniqueEmail("leaver");
        var id = await RegisterAndConfirmAsync(selfClient, email);
        var selfToken = (await CompleteAuthorizationCodeFlowAsync(selfClient, email)).access_token;

        // Self-deactivation via DELETE /accounts/me.
        var deactivate = await selfClient.SendAsync(Bearer(HttpMethod.Delete, "/accounts/me", selfToken));
        deactivate.StatusCode.Should().Be(HttpStatusCode.NoContent);

        // The deactivated profile is now hidden from reads (query filter): admin GET → 404.
        var adminClient = CreateClient();
        var adminToken = await RegisterConfirmAndGetTokenAsync(adminClient, UniqueEmail("admin-react"), admin: true);
        var hidden = await adminClient.SendAsync(Bearer(HttpMethod.Get, $"/players/{id}", adminToken));
        await hidden.ShouldBeProblemAsync(HttpStatusCode.NotFound, DomainErrors.PlayerProfile.NotFoundCode);

        // Admin reactivates the account by the same id → the player is visible again.
        var reactivate = await adminClient.SendAsync(Bearer(HttpMethod.Post, $"/admin/accounts/{id}/reactivate", adminToken));
        reactivate.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var visible = await adminClient.SendAsync(Bearer(HttpMethod.Get, $"/players/{id}", adminToken));
        visible.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Test]
    public async Task AdminDeactivate_HidesPlayer()
    {
        var adminClient = CreateClient();
        var adminToken = await RegisterConfirmAndGetTokenAsync(adminClient, UniqueEmail("admin-deact"), admin: true);

        var victimClient = CreateClient();
        var victimId = await RegisterAndConfirmAsync(victimClient, UniqueEmail("victim-deact"));

        var deactivate = await adminClient.SendAsync(
            Bearer(HttpMethod.Post, $"/admin/accounts/{victimId}/deactivate", adminToken));
        deactivate.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var hidden = await adminClient.SendAsync(Bearer(HttpMethod.Get, $"/players/{victimId}", adminToken));
        await hidden.ShouldBeProblemAsync(HttpStatusCode.NotFound, DomainErrors.PlayerProfile.NotFoundCode);
    }

    [Test]
    public async Task Deactivate_AsNonAdmin_Returns403()
    {
        var client = CreateClient();
        var token = await RegisterConfirmAndGetTokenAsync(client, UniqueEmail("not-admin-deact"));

        var response = await client.SendAsync(
            Bearer(HttpMethod.Post, $"/admin/accounts/{Guid.NewGuid()}/deactivate", token));
        await response.ShouldBeProblemAsync(HttpStatusCode.Forbidden, "General.Forbidden");
    }

    [Test]
    public async Task Reactivate_AsNonAdmin_Returns403()
    {
        var client = CreateClient();
        var token = await RegisterConfirmAndGetTokenAsync(client, UniqueEmail("not-admin-react"));

        var response = await client.SendAsync(
            Bearer(HttpMethod.Post, $"/admin/accounts/{Guid.NewGuid()}/reactivate", token));
        await response.ShouldBeProblemAsync(HttpStatusCode.Forbidden, "General.Forbidden");
    }

    [Test]
    public async Task DeactivateSelf_Anonymous_Returns401()
    {
        var client = CreateClient();
        var response = await client.DeleteAsync("/accounts/me");
        await response.ShouldBeProblemAsync(HttpStatusCode.Unauthorized, "General.Unauthorized");
    }

    private Task<PlayerDto?> GetMeAsync(string accessToken) => SendForProfileAsync(HttpMethod.Get, "/players/me", accessToken);

    private static Task<HttpResponseMessage> RenameAsync(HttpClient client, string accessToken, string nickname)
        => client.SendAsync(Bearer(HttpMethod.Put, "/players/me/nickname", accessToken, new { nickname }));

    private static async Task<List<PlayerDto>> ByIdsAsync(HttpClient client, string accessToken, Guid id)
    {
        var response = await client.SendAsync(Bearer(HttpMethod.Get, $"/players/by-ids?ids={id}", accessToken));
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

    private async Task<PlayerDto?> GetByIdAsync(HttpClient client, string accessToken, Guid id)
    {
        var response = await client.SendAsync(Bearer(HttpMethod.Get, $"/players/{id}", accessToken));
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
        Guid Id, string Nickname, string? DisplayName, string? AvatarVersion,
        DateTime RegisteredAtUtc, bool IsBanned, bool IsAdmin);

    private sealed record PageDto(
        List<PlayerDto> Items, int Page, int PageSize, int TotalItems, int TotalPages, bool HasPrevious, bool HasNext);
}
