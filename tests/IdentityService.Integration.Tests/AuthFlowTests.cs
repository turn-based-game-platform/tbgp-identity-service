using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using OpenIddict.Abstractions;
using Platform.Shared.Security;
using Platform.Shared.Testing;
using TurnBasedGame.IdentityService.Infrastructure.Data;

namespace TurnBasedGame.IdentityService.Integration.Tests;

/// <summary>
/// The auth flow over real HTTP: register → confirm email → login (cookie) → authorize (PKCE) → token exchange
/// → refresh / revoke; the login gate (ban, deactivation, confirmation); and the scopes each client may get —
/// granted = requested ∩ allowed for the client ∩ allowed for the account, re-checked on every refresh.
/// </summary>
[TestFixture]
public sealed class AuthFlowTests : IdentityIntegrationTestBase
{
    [Test]
    public async Task Register_Confirm_Login_ShouldIssueToken()
    {
        var client = CreateClient();
        await RegisterAndConfirmAsync(client, "alice@example.com", displayName: "Alice");

        var token = await CompleteAuthorizationCodeFlowAsync(client, "alice@example.com");

        token.access_token.Should().NotBeNullOrEmpty();
        token.refresh_token.Should().NotBeNullOrEmpty();
    }

    [Test]
    public async Task RefreshToken_ShouldIssueNewAccessToken()
    {
        var client = CreateClient();
        await RegisterAndConfirmAsync(client, "frank@example.com");
        var token = await CompleteAuthorizationCodeFlowAsync(client, "frank@example.com");

        var refreshResponse = await RefreshAsync(client, token.refresh_token!);

        refreshResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var refreshed = await refreshResponse.Content.ReadFromJsonAsync<TokenResponse>();
        refreshed!.access_token.Should().NotBeNullOrEmpty();
    }

    [Test]
    public async Task RevokeRefreshToken_ShouldInvalidateIt()
    {
        TestLog.Arrange("a signed-in player");
        var client = CreateClient();
        await RegisterAndConfirmAsync(client, "grace@example.com");
        var token = await CompleteAuthorizationCodeFlowAsync(client, "grace@example.com");

        TestLog.Act("the player app revokes the refresh token, then tries to use it");
        var revokeResponse = await client.PostAsync("/connect/revoke", new FormUrlEncodedContent(
        [
            new KeyValuePair<string, string>("token", token.refresh_token!),
            new KeyValuePair<string, string>("token_type_hint", "refresh_token"),
            new KeyValuePair<string, string>("client_id", BffClient.User.ClientId),
            new KeyValuePair<string, string>("client_secret", "dev-secret-change-me")
        ]));
        var refreshResponse = await RefreshAsync(client, token.refresh_token!);

        TestLog.Assert("revoked; the refresh is refused as an invalid grant");
        revokeResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        await ShouldBeInvalidGrantAsync(refreshResponse);
    }

    // ── scopes per client and account ────────────────────────────────────────────────────────────

    [Test]
    public async Task Admin_ThroughTheAdminApp_ShouldGetTheAdminScope()
    {
        var client = CreateClient();
        var userId = await RegisterAndConfirmAsync(client, "henry@example.com");
        await AssignAdminRoleAsync(userId);

        var token = await CompleteAuthorizationCodeFlowAsync(client, "henry@example.com", bff: BffClient.Admin);

        DecodeJwtScopes(token.access_token).Should().Contain(PlatformAdminRequirement.RequiredScope);
    }

    [Test]
    public async Task Admin_ThroughThePlayerApp_ShouldNotGetTheAdminScope()
    {
        var client = CreateClient();
        var userId = await RegisterAndConfirmAsync(client, "hannah@example.com");
        await AssignAdminRoleAsync(userId);

        var token = await CompleteAuthorizationCodeFlowAsync(client, "hannah@example.com", bff: BffClient.User);

        DecodeJwtScopes(token.access_token).Should().NotContain(PlatformAdminRequirement.RequiredScope,
            "the player app is never granted admin rights, even for an admin");
    }

    [Test]
    public async Task Player_ThroughTheAdminApp_ShouldBeDenied()
    {
        var client = CreateClient();
        await RegisterAndConfirmAsync(client, "ivan@example.com");

        var (authorize, _) = await AuthorizeAsync(client, "ivan@example.com", BffClient.Admin);

        var location = authorize.Headers.Location!.ToString();
        location.Should().StartWith(BffClient.Admin.RedirectUri);
        location.Should().Contain($"error={OpenIddictConstants.Errors.AccessDenied}").And.NotContain("code=");
    }

    [Test]
    public async Task AdminBan_WithBearerToken_ShouldSucceed()
    {
        // The only test here that calls a RequireAuthorization("platform.admin") endpoint with a real Bearer
        // token over HTTP (IUserContext once read the wrong claim and every admin call answered 401).
        var client = CreateClient();
        var adminToken = await RegisterConfirmAndGetTokenAsync(client, "admin-ban@example.com", admin: true);
        var playerUserId = await RegisterAndConfirmAsync(client, "player-ban@example.com");
        var playerId = await GetProfileIdByUserIdAsync(playerUserId);

        var response = await client.SendAsync(
            Bearer(HttpMethod.Post, $"/admin/players/{playerId}/ban", adminToken, new { reason = "Griefing" }));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    // ── a refresh re-checks the sign-in ──────────────────────────────────────────────────────────

    [Test]
    public async Task Refresh_AfterBan_ShouldBeAnInvalidGrant()
    {
        TestLog.Arrange("a signed-in player, then banned");
        var client = CreateClient();
        var userId = await RegisterAndConfirmAsync(client, "judy@example.com");
        var token = await CompleteAuthorizationCodeFlowAsync(client, "judy@example.com");
        await BanAsync(userId);

        TestLog.Act("the player app refreshes the session's token");
        var response = await RefreshAsync(client, token.refresh_token!);

        TestLog.Assert("invalid_grant — the code on which a client ends the session (not access_denied)");
        await ShouldBeInvalidGrantAsync(response);
    }

    [Test]
    public async Task Refresh_AfterTheAdminRoleIsTaken_ShouldBeAnInvalidGrant()
    {
        TestLog.Arrange("an admin signed in through the admin app, then the admin role is taken away");
        var client = CreateClient();
        var userId = await RegisterAndConfirmAsync(client, "kate@example.com");
        await AssignAdminRoleAsync(userId);
        var token = await CompleteAuthorizationCodeFlowAsync(client, "kate@example.com", bff: BffClient.Admin);
        await RemoveAdminRoleAsync(userId);

        TestLog.Act("the admin app refreshes the session's token");
        var response = await RefreshAsync(client, token.refresh_token!, BffClient.Admin);

        TestLog.Assert("refused: the session's admin scope is no longer the account's");
        await ShouldBeInvalidGrantAsync(response);
    }

    // ── the login gate ───────────────────────────────────────────────────────────────────────────

    [Test]
    public async Task Login_WithoutConfirmation_ShouldBeRejected()
    {
        var client = CreateClient();
        await client.PostAsJsonAsync("/register", new { email = "bob@example.com", password = "Password123", displayName = "Bob" });

        var loginResponse = await PostLoginAsync(client, "bob@example.com", "Password123");

        loginResponse.StatusCode.Should().Be(HttpStatusCode.Redirect);
        loginResponse.Headers.Location!.ToString().Should().Contain("error=invalid");
    }

    [Test]
    public async Task Login_WithWrongPassword_ShouldBeRejected()
    {
        var client = CreateClient();
        await RegisterAndConfirmAsync(client, "carol@example.com");

        var loginResponse = await PostLoginAsync(client, "carol@example.com", "WrongPassword");

        loginResponse.StatusCode.Should().Be(HttpStatusCode.Redirect);
        loginResponse.Headers.Location!.ToString().Should().Contain("error=invalid");
    }

    [Test]
    public async Task Login_AfterBan_ShouldBeRejected()
    {
        var client = CreateClient();
        var userId = await RegisterAndConfirmAsync(client, "dave@example.com");
        await BanAsync(userId);

        var loginResponse = await PostLoginAsync(client, "dave@example.com", "Password123");

        loginResponse.StatusCode.Should().Be(HttpStatusCode.Redirect);
        loginResponse.Headers.Location!.ToString().Should().Contain("error=invalid");
    }

    [Test]
    public async Task Login_AfterDeactivation_ShouldBeRejected()
    {
        var client = CreateClient();
        var userId = await RegisterAndConfirmAsync(client, "deact-login@example.com");
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
            db.PlayerProfiles.Single(p => p.UserId == userId).Deactivate();
            await db.SaveChangesAsync();
        }

        var loginResponse = await PostLoginAsync(client, "deact-login@example.com", "Password123");

        loginResponse.StatusCode.Should().Be(HttpStatusCode.Redirect);
        loginResponse.Headers.Location!.ToString().Should().Contain("error=invalid");
    }

    [Test]
    public async Task Register_DuplicateEmail_ShouldConflict()
    {
        var client = CreateClient();
        await client.PostAsJsonAsync("/register", new { email = "eve@example.com", password = "Password123", displayName = "Eve" });

        var duplicate = await client.PostAsJsonAsync("/register", new { email = "eve@example.com", password = "Password123", displayName = "Eve2" });

        duplicate.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    private async Task BanAsync(Guid userId)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        db.PlayerProfiles.Single(p => p.UserId == userId).Ban(Guid.CreateVersion7(), "Griefing");
        await db.SaveChangesAsync();
    }

    private static async Task ShouldBeInvalidGrantAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest, body);
        (await response.Content.ReadFromJsonAsync<TokenErrorResponse>())!.error
            .Should().Be(OpenIddictConstants.Errors.InvalidGrant, body);
    }
}
