using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging.Testing;
using NUnit.Framework;
using OpenIddict.Abstractions;
using Platform.Shared.Security;
using Platform.Shared.Testing;
using TurnBasedGame.IdentityService.Infrastructure.Auth;

namespace TurnBasedGame.IdentityService.Integration.Tests;

/// <summary>
/// The owner and the admins over real HTTP: the owner seeded once from the <c>Owner</c> section, holding the
/// admin rights without the admin role; only the owner makes and unmakes admins; an admin never acts against an admin or
/// the owner; the owner keeps their account. The admin actions write their business lines — the target by its ids, never
/// the ban reason.
/// </summary>
[TestFixture]
public sealed class OwnerAndAdminsTests : IdentityIntegrationTestBase
{
    private const string OwnerPassword = "Password123";
    private const string OwnerName = "platform-owner";
    private static readonly string OwnerEmail = UniqueEmail("owner");

    protected override void ConfigureSettings(IWebHostBuilder builder)
    {
        builder.UseSetting("Owner:Email", OwnerEmail);
        builder.UseSetting("Owner:Password", OwnerPassword);
        builder.UseSetting("Owner:DisplayName", OwnerName);
    }

    // The test host logs Warning and above; the business lines are Information, so this provider takes them all.
    protected override void ConfigureTestServices(IServiceCollection services) =>
        services.AddLogging(logging => logging.AddFakeLogging().AddFilter<FakeLoggerProvider>(null, LogLevel.Information));

    [Test]
    public async Task TheOwner_ShouldBeSeededOnce_AndNeverChangedByALaterStart()
    {
        TestLog.Arrange("the service started with the owner configured");
        var owner = (await OwnersAsync()).Should().ContainSingle().Subject;
        owner.Email.Should().Be(OwnerEmail);
        owner.EmailConfirmed.Should().BeTrue();

        TestLog.Act("later starts — with the same section, and with another owner configured");
        await OwnerSeeder.SeedAsync(Factory.Services, OwnerOptions(OwnerEmail), ownerRequired: true, NullLogger.Instance);
        var otherEmail = UniqueEmail("other-owner");
        await OwnerSeeder.SeedAsync(Factory.Services, OwnerOptions(otherEmail), ownerRequired: true, NullLogger.Instance);

        TestLog.Assert("still the one owner, and no account for the other address");
        (await OwnersAsync()).Should().ContainSingle().Which.Id.Should().Be(owner.Id);
        using var scope = Factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser<Guid>>>();
        (await users.FindByEmailAsync(otherEmail)).Should().BeNull();
    }

    [Test]
    public async Task TheOwner_ShouldHoldTheAdminRights_AndBeSeenAsAnAdmin_NotAsTheOwner()
    {
        TestLog.Act("the owner signs in through the admin app; a player looks at the owner's profile");
        var ownerToken = await OwnerTokenAsync();
        var ownerProfile = await MeAsync(ownerToken);
        var playerToken = await RegisterConfirmAndGetTokenAsync(CreateClient(), UniqueEmail("onlooker"));
        var seen = await ProfileAsync(playerToken, ownerProfile.GetProperty("id").GetGuid());

        TestLog.Assert("the admin scope without the admin role, an activated profile with the admin badge, nothing about the owner");
        DecodeJwtScopes(ownerToken).Should().Contain(PlatformAdminRequirement.RequiredScope);
        seen.GetProperty("isAdmin").GetBoolean().Should().BeTrue();
        seen.EnumerateObject().Select(p => p.Name).Should().NotContain(name => name.Contains("owner", StringComparison.OrdinalIgnoreCase));
    }

    [Test]
    public async Task TheOwner_ShouldMakeAnAdmin_AndTakeTheRoleBack()
    {
        TestLog.Arrange("a player, and the owner signed in through the admin app");
        var ownerToken = await OwnerTokenAsync();
        var email = UniqueEmail("future-admin");
        var playerClient = CreateClient();
        var userId = await RegisterAndConfirmAsync(playerClient, email);
        var profileId = await GetProfileIdByUserIdAsync(userId);

        TestLog.Act("the owner grants the admin role");
        (await OwnerActionAsync(ownerToken, profileId, "grant-admin")).StatusCode.Should().Be(HttpStatusCode.OK);

        TestLog.Assert("the badge shows at once, the admin app grants the admin scope, the grant is logged");
        (await ProfileAsync(ownerToken, profileId)).GetProperty("isAdmin").GetBoolean().Should().BeTrue();
        var adminSession = await CompleteAuthorizationCodeFlowAsync(playerClient, email, bff: BffClient.Admin);
        DecodeJwtScopes(adminSession.access_token).Should().Contain(PlatformAdminRequirement.RequiredScope);
        BusinessLine("AdminRoleGranted", profileId).Should().NotBeNull();

        TestLog.Act("the owner takes the role back");
        (await OwnerActionAsync(ownerToken, profileId, "revoke-admin")).StatusCode.Should().Be(HttpStatusCode.OK);

        TestLog.Assert("the badge goes at once, the admin session's refresh is refused, both are logged");
        (await ProfileAsync(ownerToken, profileId)).GetProperty("isAdmin").GetBoolean().Should().BeFalse();
        var refresh = await RefreshAsync(CreateClient(), adminSession.refresh_token!, BffClient.Admin);
        refresh.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await refresh.Content.ReadFromJsonAsync<TokenErrorResponse>())!.error.Should().Be(OpenIddictConstants.Errors.InvalidGrant);
        BusinessLine("AdminRoleRevoked", profileId).Should().NotBeNull();
        Logs().Should().Contain(r => r.Id.Name == "RefreshRejectedScopes"
                && r.StructuredState != null
                && r.StructuredState.Contains(new KeyValuePair<string, string?>("TargetUserId", userId.ToString())),
            "the refused refresh names its account as the target: a request's caller is the platform's UserId on every line");
    }

    [Test]
    public async Task AnAdmin_ShouldNotMakeOrUnmakeAdmins()
    {
        TestLog.Arrange("an admin the owner made, and a player");
        var ownerToken = await OwnerTokenAsync();
        var (adminToken, adminProfileId) = await AdminAsync(ownerToken, "admin-not-owner");
        var (_, playerProfileId, _) = await PlayerAsync("player-not-promoted");

        TestLog.Act("the admin grants the player the role, and takes their own away");
        var grant = await OwnerActionAsync(adminToken, playerProfileId, "grant-admin");
        var revoke = await OwnerActionAsync(adminToken, adminProfileId, "revoke-admin");

        TestLog.Assert("both refused — managing the admins is the owner's");
        grant.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        revoke.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Test]
    public async Task AnAdmin_ShouldNotBanOrDeactivate_AnotherAdminOrTheOwner()
    {
        TestLog.Arrange("two admins the owner made");
        var ownerToken = await OwnerTokenAsync();
        var ownerProfileId = (await MeAsync(ownerToken)).GetProperty("id").GetGuid();
        var (adminToken, _) = await AdminAsync(ownerToken, "admin-acting");
        var (_, otherAdminProfileId) = await AdminAsync(ownerToken, "admin-protected");

        foreach (var target in new[] { otherAdminProfileId, ownerProfileId })
        {
            TestLog.Act($"the admin bans and deactivates {(target == ownerProfileId ? "the owner" : "the other admin")}");
            var ban = await SendAsync(adminToken, HttpMethod.Post, $"/admin/players/{target}/ban", new { reason = "no reason" });
            var deactivate = await SendAsync(adminToken, HttpMethod.Post, $"/players/{target}/deactivate");

            TestLog.Assert("both refused as protected");
            await ShouldBeRefusedAsync(ban, HttpStatusCode.Forbidden, "Roles.Protected");
            await ShouldBeRefusedAsync(deactivate, HttpStatusCode.Forbidden, "Roles.Protected");
        }
    }

    [Test]
    public async Task TheOwner_ShouldKeepTheirAccountAndRights_AndNotPromoteABannedPlayer()
    {
        TestLog.Arrange("the owner, and a player the owner bans");
        var ownerToken = await OwnerTokenAsync();
        var ownerProfileId = (await MeAsync(ownerToken)).GetProperty("id").GetGuid();
        var (_, bannedProfileId, _) = await PlayerAsync("banned-not-promoted");
        (await SendAsync(ownerToken, HttpMethod.Post, $"/admin/players/{bannedProfileId}/ban", new { reason = "spam" }))
            .StatusCode.Should().Be(HttpStatusCode.OK);

        TestLog.Act("the owner deactivates their own account, changes their own rights, makes the banned player an admin");
        var deactivate = await SendAsync(ownerToken, HttpMethod.Delete, "/players/me");
        var revokeOwn = await OwnerActionAsync(ownerToken, ownerProfileId, "revoke-admin");
        var grantBanned = await OwnerActionAsync(ownerToken, bannedProfileId, "grant-admin");

        TestLog.Assert("each refused, with its reason");
        await ShouldBeRefusedAsync(deactivate, HttpStatusCode.Conflict, "Roles.OwnerCannotDeactivate");
        await ShouldBeRefusedAsync(revokeOwn, HttpStatusCode.Conflict, "Roles.OwnerFixed");
        await ShouldBeRefusedAsync(grantBanned, HttpStatusCode.Conflict, "Roles.NotEligible");
    }

    [Test]
    public async Task TheAccountActions_ShouldBeLogged_WithTheirTarget_AndNeverTheBanReason()
    {
        TestLog.Arrange("a player, and the owner acting as an admin");
        var ownerToken = await OwnerTokenAsync();
        var (_, profileId, userId) = await PlayerAsync("logged-target");
        var reason = $"reason-{Guid.NewGuid():N}";

        TestLog.Act("ban, unban, deactivate and reactivate the player; another player deactivates their own account");
        (await SendAsync(ownerToken, HttpMethod.Post, $"/admin/players/{profileId}/ban", new { reason })).StatusCode.Should().Be(HttpStatusCode.OK);
        (await SendAsync(ownerToken, HttpMethod.Post, $"/admin/players/{profileId}/unban")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await SendAsync(ownerToken, HttpMethod.Post, $"/players/{profileId}/deactivate")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await SendAsync(ownerToken, HttpMethod.Post, $"/admin/players/{profileId}/reactivate")).StatusCode.Should().Be(HttpStatusCode.OK);
        var (leaverToken, leaverProfileId, _) = await PlayerAsync("leaver");
        (await SendAsync(leaverToken, HttpMethod.Delete, "/players/me")).StatusCode.Should().Be(HttpStatusCode.NoContent);

        TestLog.Assert("one line for each, naming the profile and the account; the reason nowhere");
        foreach (var line in new[] { "PlayerBanned", "PlayerUnbanned", "PlayerDeactivated", "PlayerReactivated" })
        {
            var record = BusinessLine(line, profileId);
            record.Should().NotBeNull($"the {line} line should name the player");
            record!.Level.Should().Be(LogLevel.Information);
            record.StructuredState.Should().Contain(new KeyValuePair<string, string?>("TargetUserId", userId.ToString()));
        }

        BusinessLine("AccountDeactivated", leaverProfileId).Should().NotBeNull();
        Logs().Should().NotContain(r => r.Message.Contains(reason)
            || r.StructuredState != null && r.StructuredState.Any(p => p.Value != null && p.Value.Contains(reason)));
    }

    private static OwnerOptions OwnerOptions(string email) =>
        new() { Email = email, Password = OwnerPassword, DisplayName = OwnerName };

    /// <summary>The owner's access token through the admin app, as the admin SPA would hold it.</summary>
    private async Task<string> OwnerTokenAsync() =>
        (await CompleteAuthorizationCodeFlowAsync(CreateClient(), OwnerEmail, OwnerPassword, BffClient.Admin)).access_token;

    /// <summary>A confirmed player signed in through the player app: their token, profile id and account id.</summary>
    private async Task<(string Token, Guid ProfileId, Guid UserId)> PlayerAsync(string prefix)
    {
        var client = CreateClient();
        var email = UniqueEmail(prefix);
        var userId = await RegisterAndConfirmAsync(client, email);
        var token = await CompleteAuthorizationCodeFlowAsync(client, email);
        return (token.access_token, await GetProfileIdByUserIdAsync(userId), userId);
    }

    /// <summary>A player the owner made an admin, signed in through the admin app: their token and profile id.</summary>
    private async Task<(string Token, Guid ProfileId)> AdminAsync(string ownerToken, string prefix)
    {
        var client = CreateClient();
        var email = UniqueEmail(prefix);
        var profileId = await GetProfileIdByUserIdAsync(await RegisterAndConfirmAsync(client, email));
        (await OwnerActionAsync(ownerToken, profileId, "grant-admin")).StatusCode.Should().Be(HttpStatusCode.OK);
        var token = await CompleteAuthorizationCodeFlowAsync(client, email, bff: BffClient.Admin);
        return (token.access_token, profileId);
    }

    private Task<HttpResponseMessage> OwnerActionAsync(string token, Guid profileId, string action) =>
        SendAsync(token, HttpMethod.Post, $"/admin/players/{profileId}/{action}");

    private Task<HttpResponseMessage> SendAsync(string token, HttpMethod method, string path, object? body = null) =>
        CreateClient().SendAsync(Bearer(method, path, token, body));

    private async Task<JsonElement> MeAsync(string token)
    {
        var response = await SendAsync(token, HttpMethod.Get, "/players/me");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private async Task<JsonElement> ProfileAsync(string token, Guid profileId)
    {
        var response = await SendAsync(token, HttpMethod.Get, $"/players/{profileId}");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task ShouldBeRefusedAsync(HttpResponseMessage response, HttpStatusCode status, string errorCode)
    {
        response.StatusCode.Should().Be(status);
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errorCode").GetString().Should().Be(errorCode);
    }

    private async Task<IList<IdentityUser<Guid>>> OwnersAsync()
    {
        using var scope = Factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser<Guid>>>();
        return await users.GetUsersInRoleAsync(AccountRoles.Owner);
    }

    private IReadOnlyList<FakeLogRecord> Logs() => Factory.Services.GetFakeLogCollector().GetSnapshot();

    /// <summary>The business line of that name about that player, if one was written.</summary>
    private FakeLogRecord? BusinessLine(string name, Guid profileId) =>
        Logs().LastOrDefault(r => r.Id.Name == name
            && r.StructuredState != null
            && r.StructuredState.Contains(new KeyValuePair<string, string?>("PlayerId", profileId.ToString())));
}
