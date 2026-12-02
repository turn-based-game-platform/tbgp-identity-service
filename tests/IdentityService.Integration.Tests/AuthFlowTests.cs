using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using OpenIddict.Abstractions;
using Platform.Shared.Kernel.Primitives;
using Platform.Shared.Security;
using Platform.Shared.Testing;
using TurnBasedGame.IdentityService.Domain.Errors;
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
    /// <summary>Not the default (5 minutes), so a token living this long proves the setting is read.</summary>
    private static readonly TimeSpan AccessTokenLifetime = TimeSpan.FromMinutes(7);

    /// <summary>Tells this run's addresses apart: the run's database is shared with every other fixture.</summary>
    private static readonly string Run = Guid.NewGuid().ToString("N")[..8];

    protected override void ConfigureSettings(IWebHostBuilder builder) =>
        builder.UseSetting("Auth:AccessTokenLifetime", AccessTokenLifetime.ToString("c"));

    /// <summary>This run's own address for a name — the same one each time a test asks.</summary>
    private static string Email(string name) => $"{name}-{Run}@example.com";

    [Test]
    public async Task AnAccessToken_ShouldLiveTheConfiguredLifetime()
    {
        // The services trust an access token until it expires, so its lifetime is how long a ban takes to reach them.
        var client = CreateClient();
        var email = UniqueEmail("token-lifetime");
        await RegisterAndConfirmAsync(client, email);

        var token = await CompleteAuthorizationCodeFlowAsync(client, email);

        var claims = DecodeJwtPayload(token.access_token);
        var lifetime = claims.GetProperty("exp").GetInt64() - claims.GetProperty("iat").GetInt64();
        lifetime.Should().Be((long)AccessTokenLifetime.TotalSeconds);
    }

    [Test]
    public async Task Register_Confirm_Login_ShouldIssueToken()
    {
        var client = CreateClient();
        await RegisterAndConfirmAsync(client, Email("alice"));

        var token = await CompleteAuthorizationCodeFlowAsync(client, Email("alice"));

        token.access_token.Should().NotBeNullOrEmpty();
        token.refresh_token.Should().NotBeNullOrEmpty();
    }

    [Test]
    public async Task Authorize_WithoutASignInHere_ShouldLeadToTheSignIn_WhichReturnsToTheRequest()
    {
        TestLog.Arrange("a confirmed player not signed in here");
        var client = CreateClient();
        var email = UniqueEmail("authorize-first");
        await RegisterAndConfirmAsync(client, email);
        var (request, _) = AuthorizationRequest(BffClient.User);

        TestLog.Act("an app asks for a sign-in");
        var authorize = await client.GetAsync(request);

        TestLog.Assert("on to the sign-in page, carrying the very request back; signing in there returns the app its code");
        authorize.StatusCode.Should().Be(HttpStatusCode.Redirect);
        var signIn = authorize.Headers.Location!;
        signIn.AbsolutePath.Should().Be("/login");
        var returnUrl = System.Web.HttpUtility.ParseQueryString(signIn.Query)["returnUrl"];
        returnUrl.Should().Be(request);
        var signedIn = await PostLoginAsync(client, email, Password, returnUrl);
        signedIn.Headers.Location!.OriginalString.Should().Be(request);
        (await client.GetAsync(request)).Headers.Location!.ToString().Should()
            .StartWith(BffClient.User.RedirectUri).And.Contain("code=");
    }

    [Test]
    public async Task Authorize_WithoutASignInHere_AskingForNoPage_ShouldTellTheAppTheSignInIsRequired()
    {
        // prompt=none: the app asks to show the player no page; with no sign-in here the answer is the app's to handle
        // (OpenID Connect Core 3.1.2.6), never the sign-in page.
        var (request, _) = AuthorizationRequest(BffClient.User);

        var authorize = await CreateClient().GetAsync($"{request}&prompt=none");

        authorize.StatusCode.Should().Be(HttpStatusCode.Redirect);
        var location = authorize.Headers.Location!.ToString();
        location.Should().StartWith(BffClient.User.RedirectUri);
        location.Should().Contain($"error={OpenIddictConstants.Errors.LoginRequired}").And.NotContain("code=");
    }

    [Test]
    public async Task RefreshToken_ShouldIssueNewAccessToken()
    {
        var client = CreateClient();
        await RegisterAndConfirmAsync(client, Email("frank"));
        var token = await CompleteAuthorizationCodeFlowAsync(client, Email("frank"));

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
        await RegisterAndConfirmAsync(client, Email("grace"));
        var token = await CompleteAuthorizationCodeFlowAsync(client, Email("grace"));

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
    public async Task Admin_SignedInWithAKey_ThroughTheAdminApp_ShouldGetTheAdminScope_AndKeepItOnARefresh()
    {
        TestLog.Arrange("an admin");
        var client = CreateClient();
        var userId = await RegisterAndConfirmAsync(client, Email("henry"));
        await AssignAdminRoleAsync(userId);

        TestLog.Act("signed in with a key, the admin app gets its tokens, then refreshes them");
        var token = await AdminTokensAsync(client, Email("henry"));
        var refresh = await RefreshAsync(CreateClient(), token.refresh_token!, BffClient.Admin);

        TestLog.Assert("the admin scope, and again after the refresh — the refresh token keeps the sign-in's method");
        DecodeJwtScopes(token.access_token).Should().Contain(PlatformAdminRequirement.RequiredScope);
        refresh.StatusCode.Should().Be(HttpStatusCode.OK, await refresh.Content.ReadAsStringAsync());
        DecodeJwtScopes((await refresh.Content.ReadFromJsonAsync<TokenResponse>())!.access_token)
            .Should().Contain(PlatformAdminRequirement.RequiredScope);
    }

    [Test]
    public async Task Admin_SignedInWithThePassword_ShouldBeDeniedTheAdminApp_ButNotThePlayerApp()
    {
        TestLog.Arrange("an admin signed in here with the password");
        var client = CreateClient();
        var userId = await RegisterAndConfirmAsync(client, Email("helen"));
        await AssignAdminRoleAsync(userId);
        (await PostLoginAsync(client, Email("helen"), Password)).StatusCode.Should().Be(HttpStatusCode.Redirect);

        TestLog.Act("the admin app, then the player app ask for a sign-in");
        var admin = await client.GetAsync(AuthorizationRequest(BffClient.Admin).Path);
        var player = await TokensOfSignInAsync(client);

        TestLog.Assert("the admin app is refused — a password opens no admin app; the player app gets its tokens");
        var location = admin.Headers.Location!.ToString();
        location.Should().StartWith(BffClient.Admin.RedirectUri);
        location.Should().Contain($"error={OpenIddictConstants.Errors.AccessDenied}").And.NotContain("code=");
        player.access_token.Should().NotBeNullOrEmpty();
    }

    [Test]
    public async Task TheSignInPage_OfTheAdminApp_ShouldOfferAPasskeyAlone_AndTheWayToAddOne()
    {
        // What the page offers is read from the request it returns to; the player app's page offers the password too.
        var (adminRequest, _) = AuthorizationRequest(BffClient.Admin);
        var (playerRequest, _) = AuthorizationRequest(BffClient.User);

        var adminPage = await CreateClient().GetStringAsync(PageLinkToSignIn(adminRequest));
        var playerPage = await CreateClient().GetStringAsync(PageLinkToSignIn(playerRequest));

        adminPage.Should().Contain("The admin app signs in with a passkey.")
            .And.Contain("data-signs-in-with-passkey")
            .And.NotContain("name=\"password\"")
            .And.Contain($"href=\"/login?returnUrl={Uri.EscapeDataString("/account/security")}\"");
        playerPage.Should().Contain("name=\"password\"").And.Contain("data-signs-in-with-passkey")
            .And.NotContain("The admin app signs in with a passkey.");
    }

    private static string PageLinkToSignIn(string returnUrl) => $"/login?returnUrl={Uri.EscapeDataString(returnUrl)}";

    [Test]
    public async Task Admin_ThroughThePlayerApp_ShouldNotGetTheAdminScope()
    {
        var client = CreateClient();
        var userId = await RegisterAndConfirmAsync(client, Email("hannah"));
        await AssignAdminRoleAsync(userId);

        var token = await CompleteAuthorizationCodeFlowAsync(client, Email("hannah"), bff: BffClient.User);

        DecodeJwtScopes(token.access_token).Should().NotContain(PlatformAdminRequirement.RequiredScope,
            "the player app is never granted admin rights, even for an admin");
    }

    [Test]
    public async Task ThePlayerApp_AskingForTheAdminScope_ShouldBeRefusedByItsPermissions_EvenForAnAdmin()
    {
        // The client's part of the grant is the server's own: a scope the client is not permitted (its application's
        // permissions) is refused before any handler of this service runs — an invalid request, on the server's page,
        // not back to the app; the account's part is ScopeGrant's.
        var client = CreateClient();
        var email = UniqueEmail("player-app-admin-scope");
        var userId = await RegisterAndConfirmAsync(client, email);
        await AssignAdminRoleAsync(userId);
        (await PostLoginAsync(client, email, Password)).StatusCode.Should().Be(HttpStatusCode.Redirect);

        var authorize = await client.GetAsync(AuthorizationRequest(BffClient.User with { Scope = BffClient.Admin.Scope }).Path);

        authorize.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await authorize.Content.ReadAsStringAsync()).Should()
            .Contain($"error:{OpenIddictConstants.Errors.InvalidRequest}")
            .And.Contain("This client application is not allowed to use the specified scope.");
    }

    [Test]
    public async Task Player_ThroughTheAdminApp_ShouldBeDenied()
    {
        var client = CreateClient();
        await RegisterAndConfirmAsync(client, Email("ivan"));

        var (authorize, _) = await AuthorizeAsync(client, Email("ivan"), BffClient.Admin);

        var location = authorize.Headers.Location!.ToString();
        location.Should().StartWith(BffClient.Admin.RedirectUri);
        location.Should().Contain($"error={OpenIddictConstants.Errors.AccessDenied}").And.NotContain("code=");
    }

    [Test]
    public async Task AdminBan_WithBearerToken_ShouldSucceed()
    {
        // The only test here that calls a RequireAuthorization(PlatformPolicies.Admin) endpoint with a real Bearer
        // token over HTTP (IUserContext once read the wrong claim and every admin call answered 401).
        var client = CreateClient();
        var adminToken = await RegisterConfirmAndGetTokenAsync(client, Email("admin-ban"), admin: true);
        var playerId = await RegisterAndConfirmAsync(client, Email("player-ban"));

        var response = await client.SendAsync(
            Bearer(HttpMethod.Post, $"/admin/accounts/{playerId}/ban", adminToken, new { reason = "Griefing" }));

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    // ── a refresh re-checks the sign-in ──────────────────────────────────────────────────────────

    [Test]
    public async Task Refresh_AfterBan_ShouldBeAnInvalidGrant()
    {
        TestLog.Arrange("a signed-in player, then banned");
        var client = CreateClient();
        var userId = await RegisterAndConfirmAsync(client, Email("judy"));
        var token = await CompleteAuthorizationCodeFlowAsync(client, Email("judy"));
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
        var userId = await RegisterAndConfirmAsync(client, Email("kate"));
        await AssignAdminRoleAsync(userId);
        var token = await AdminTokensAsync(client, Email("kate"));
        await RemoveAdminRoleAsync(userId);

        TestLog.Act("the admin app refreshes the session's token");
        var response = await RefreshAsync(client, token.refresh_token!, BffClient.Admin);

        TestLog.Assert("refused: the session's admin scope is no longer the account's");
        await ShouldBeInvalidGrantAsync(response);
    }

    // ── the login gate ───────────────────────────────────────────────────────────────────────────

    [Test]
    public async Task Login_WithoutConfirmation_ShouldBeRejected_AndOfferTheEmailAgain()
    {
        var client = CreateClient();
        await RegisterAsync(client, Email("bob"));

        var loginResponse = await PostLoginAsync(client, Email("bob"), Password);

        var page = await ShouldBeRejectedAsync(loginResponse, DomainErrors.Account.EmailNotConfirmed());
        page.Should().Contain("href=\"/register/sent\"", "the page offers to send the confirmation email again");
    }

    [Test]
    public async Task Login_WithWrongPassword_ShouldBeRejected()
    {
        var client = CreateClient();
        await RegisterAndConfirmAsync(client, Email("carol"));

        var loginResponse = await PostLoginAsync(client, Email("carol"), "WrongPassword");

        await ShouldBeRejectedAsync(loginResponse, DomainErrors.Account.InvalidCredentials());
    }

    [Test]
    public async Task Login_AfterBan_ShouldBeRejected()
    {
        var client = CreateClient();
        var userId = await RegisterAndConfirmAsync(client, Email("dave"));
        await BanAsync(userId);

        var loginResponse = await PostLoginAsync(client, Email("dave"), Password);

        await ShouldBeRejectedAsync(loginResponse, DomainErrors.Account.Banned());
    }

    [Test]
    public async Task Login_AfterDeactivation_ShouldBeRejected()
    {
        var client = CreateClient();
        var userId = await RegisterAndConfirmAsync(client, Email("deact-login"));
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
            db.PlayerProfiles.Single(p => p.Id == userId).Deactivate(DateTime.UtcNow);
            await db.SaveChangesAsync();
        }

        var loginResponse = await PostLoginAsync(client, Email("deact-login"), Password);

        await ShouldBeRejectedAsync(loginResponse, DomainErrors.Account.Deactivated());
    }

    /// <summary>A refused sign-in: the page again (no login cookie), saying why. Returns the page.</summary>
    private static async Task<string> ShouldBeRejectedAsync(HttpResponseMessage response, Error reason)
    {
        var page = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest, page);
        var cookies = response.Headers.TryGetValues("Set-Cookie", out var set) ? set : [];
        cookies.Should().NotContain(c => c.StartsWith($".AspNetCore.{IdentityConstants.ApplicationScheme}=", StringComparison.Ordinal),
            "a refused sign-in sets no login cookie");
        page.Should().Contain(reason.Message);
        return page;
    }

    /// <summary>Bans the account straight in the database, in the name of an admin account (the database holds a ban to one).</summary>
    private async Task BanAsync(Guid accountId)
    {
        var adminId = await CreateBareAccountAsync("banning-admin");
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        db.PlayerProfiles.Single(p => p.Id == accountId).Ban(adminId, "Griefing", DateTime.UtcNow);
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
