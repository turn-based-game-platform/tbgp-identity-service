using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NUnit.Framework;
using OpenIddict.Abstractions;
using Testcontainers.PostgreSql;
using TurnBasedGame.IdentityService.Infrastructure.Data;

namespace TurnBasedGame.IdentityService.Integration.Tests;

/// <summary>
/// End-to-end auth flow over real HTTP (WebApplicationFactory + Testcontainers PostgreSQL):
/// register → confirm email → login (cookie) → authorize (PKCE) → token exchange → ban → rejected.
/// </summary>
[TestFixture]
public sealed class AuthFlowTests
{
    private PostgreSqlContainer _container = null!;
    private WebApplicationFactory<Program> _factory = null!;

    [OneTimeSetUp]
    public async Task OneTimeSetUp()
    {
        _container = new PostgreSqlBuilder("postgres:16-alpine")
            .WithDatabase("identity_service")
            .WithUsername("identity_service_user")
            .WithPassword("test")
            .Build();

        await _container.StartAsync();

        _factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Testing");
                builder.UseSetting("ConnectionStrings:Default", _container.GetConnectionString());
                builder.UseSetting("RabbitMQ:Host", "localhost");
                builder.ConfigureLogging(logging =>
                {
                    logging.ClearProviders();
                    logging.AddConsole();
                    logging.SetMinimumLevel(LogLevel.Debug);
                });
            });

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        await db.Database.MigrateAsync();

        await SeedClientAsync();
    }

    [OneTimeTearDown]
    public async Task OneTimeTearDown()
    {
        if (_factory is not null)
        {
            await _factory.DisposeAsync();
        }

        if (_container is not null)
        {
            await _container.DisposeAsync();
        }
    }

    [Test]
    public async Task Register_Confirm_Login_ShouldIssueToken()
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = true });

        // 1. Register
        var registerResponse = await client.PostAsJsonAsync("/register", new
        {
            email = "alice@example.com",
            password = "Password123",
            displayName = "Alice"
        });
        registerResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var registerBody = await registerResponse.Content.ReadFromJsonAsync<RegisterResponse>();
        registerBody.Should().NotBeNull();

        // 2. Confirm email
        var confirmToken = await GetConfirmationTokenAsync(registerBody!.userId);
        var confirmResponse = await client.PostAsJsonAsync("/confirm-email", new
        {
            userId = registerBody.userId,
            token = confirmToken
        });
        confirmResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        // 3. Full Authorization Code + PKCE flow
        var token = await CompleteAuthorizationCodeFlowAsync(client, "alice@example.com", "Password123");
        token.access_token.Should().NotBeNullOrEmpty();
        token.refresh_token.Should().NotBeNullOrEmpty();
    }

    [Test]
    public async Task RefreshToken_ShouldIssueNewAccessToken()
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = true });

        await RegisterAndConfirmAsync(client, "frank@example.com", "Password123");

        var token = await CompleteAuthorizationCodeFlowAsync(client, "frank@example.com", "Password123");
        token.refresh_token.Should().NotBeNullOrEmpty();

        // Exchange the refresh token for a new access token.
        var refreshResponse = await client.PostAsync("/connect/token", new FormUrlEncodedContent(
        [
            new KeyValuePair<string, string>("grant_type", "refresh_token"),
            new KeyValuePair<string, string>("refresh_token", token.refresh_token!),
            new KeyValuePair<string, string>("client_id", "user-bff"),
            new KeyValuePair<string, string>("client_secret", "dev-secret-change-me")
        ]));
        refreshResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var refreshed = await refreshResponse.Content.ReadFromJsonAsync<TokenResponse>();
        refreshed!.access_token.Should().NotBeNullOrEmpty();
    }

    [Test]
    public async Task RevokeRefreshToken_ShouldInvalidateIt()
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = true });

        await RegisterAndConfirmAsync(client, "grace@example.com", "Password123");

        var token = await CompleteAuthorizationCodeFlowAsync(client, "grace@example.com", "Password123");
        token.refresh_token.Should().NotBeNullOrEmpty();

        // Revoke the refresh token.
        var revokeResponse = await client.PostAsync("/connect/revoke", new FormUrlEncodedContent(
        [
            new KeyValuePair<string, string>("token", token.refresh_token!),
            new KeyValuePair<string, string>("token_type_hint", "refresh_token"),
            new KeyValuePair<string, string>("client_id", "user-bff"),
            new KeyValuePair<string, string>("client_secret", "dev-secret-change-me")
        ]));
        revokeResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        // The revoked refresh token must no longer be usable.
        var refreshResponse = await client.PostAsync("/connect/token", new FormUrlEncodedContent(
        [
            new KeyValuePair<string, string>("grant_type", "refresh_token"),
            new KeyValuePair<string, string>("refresh_token", token.refresh_token!),
            new KeyValuePair<string, string>("client_id", "user-bff"),
            new KeyValuePair<string, string>("client_secret", "dev-secret-change-me")
        ]));
        refreshResponse.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Test]
    public async Task AdminRole_ShouldGetPlatformAdminScope()
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = true });

        var userId = await RegisterAndConfirmAsync(client, "henry@example.com", "Password123");

        // Assign the Admin role directly via UserManager.
        using (var scope = _factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<Microsoft.AspNetCore.Identity.UserManager<Microsoft.AspNetCore.Identity.IdentityUser<Guid>>>();
            var roleManager = scope.ServiceProvider.GetRequiredService<Microsoft.AspNetCore.Identity.RoleManager<Microsoft.AspNetCore.Identity.IdentityRole<Guid>>>();
            if (!await roleManager.RoleExistsAsync("Admin"))
            {
                await roleManager.CreateAsync(new Microsoft.AspNetCore.Identity.IdentityRole<Guid>("Admin"));
            }
            var user = await userManager.FindByIdAsync(userId.ToString());
            await userManager.AddToRoleAsync(user!, "Admin");
        }

        var token = await CompleteAuthorizationCodeFlowAsync(client, "henry@example.com", "Password123");

        // Decode the JWT payload and assert the platform.admin scope is present.
        var scopes = DecodeJwtScopes(token.access_token);
        scopes.Should().Contain("platform.admin");
    }

    /// <summary>
    /// Regression test for a bug where Identity's own admin endpoints returned 401
    /// even with a valid admin token: <c>IUserContext.UserId</c> read
    /// <c>ClaimTypes.NameIdentifier</c>, but OpenIddict's local token validation
    /// (<c>UseLocalServer</c>) keeps the raw OAuth "sub" claim and does not remap it
    /// to that legacy URI (unlike JwtBearer's default inbound claim mapping). This
    /// is the only test in the suite that calls a <c>RequireAuthorization("platform.admin")</c>
    /// endpoint with a real Bearer token over HTTP — exercising the full
    /// authenticate → authorize → handler path that the cookie-based tests above skip.
    /// </summary>
    [Test]
    public async Task AdminBan_WithBearerToken_ShouldSucceed()
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = true });

        var adminId = await RegisterAndConfirmAsync(client, "admin-ban@example.com", "Password123");
        var playerUserId = await RegisterAndConfirmAsync(client, "player-ban@example.com", "Password123");

        Guid playerId;
        using (var scope = _factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<Microsoft.AspNetCore.Identity.UserManager<Microsoft.AspNetCore.Identity.IdentityUser<Guid>>>();
            var roleManager = scope.ServiceProvider.GetRequiredService<Microsoft.AspNetCore.Identity.RoleManager<Microsoft.AspNetCore.Identity.IdentityRole<Guid>>>();
            if (!await roleManager.RoleExistsAsync("Admin"))
            {
                await roleManager.CreateAsync(new Microsoft.AspNetCore.Identity.IdentityRole<Guid>("Admin"));
            }
            var user = await userManager.FindByIdAsync(adminId.ToString());
            await userManager.AddToRoleAsync(user!, "Admin");

            // The ban endpoint's route id is PlayerProfile.Id, NOT the Identity UserId
            // returned by /register. Look up the profile id by UserId.
            var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
            playerId = db.PlayerProfiles.Single(p => p.UserId == playerUserId).Id;
        }

        var token = await CompleteAuthorizationCodeFlowAsync(client, "admin-ban@example.com", "Password123");

        var request = new HttpRequestMessage(HttpMethod.Post, $"/admin/players/{playerId}/ban");
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token.access_token);
        request.Content = JsonContent.Create(new { reason = "Griefing" });
        var response = await client.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Test]
    public async Task RegularUser_ShouldNotGetPlatformAdminScope()
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = true });

        await RegisterAndConfirmAsync(client, "iris@example.com", "Password123");

        var token = await CompleteAuthorizationCodeFlowAsync(client, "iris@example.com", "Password123");

        var scopes = DecodeJwtScopes(token.access_token);
        scopes.Should().NotContain("platform.admin");
    }

    [Test]
    public async Task Login_WithoutConfirmation_ShouldBeRejected()
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = true });

        await client.PostAsJsonAsync("/register", new
        {
            email = "bob@example.com",
            password = "Password123",
            displayName = "Bob"
        });

        // Login is rejected at the login endpoint (email unconfirmed) — no cookie issued.
        var loginResponse = await PostLoginAsync(client, "bob@example.com", "Password123");
        loginResponse.StatusCode.Should().Be(HttpStatusCode.Redirect);
        loginResponse.Headers.Location!.ToString().Should().Contain("error=invalid");
    }

    [Test]
    public async Task Login_WithWrongPassword_ShouldBeRejected()
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = true });

        await RegisterAndConfirmAsync(client, "carol@example.com", "Password123");

        var loginResponse = await PostLoginAsync(client, "carol@example.com", "WrongPassword");
        loginResponse.StatusCode.Should().Be(HttpStatusCode.Redirect);
        loginResponse.Headers.Location!.ToString().Should().Contain("error=invalid");
    }

    [Test]
    public async Task Login_AfterBan_ShouldBeRejected()
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = true });

        var userId = await RegisterAndConfirmAsync(client, "dave@example.com", "Password123");

        // Ban via direct DB access (fixture): set PlayerProfile.IsBanned = true.
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
            var profile = db.PlayerProfiles.Single(p => p.UserId == userId);
            profile.Ban(Guid.CreateVersion7(), "Griefing");
            await db.SaveChangesAsync();
        }

        // Login is rejected at the login endpoint (banned) — no cookie issued.
        var loginResponse = await PostLoginAsync(client, "dave@example.com", "Password123");
        loginResponse.StatusCode.Should().Be(HttpStatusCode.Redirect);
        loginResponse.Headers.Location!.ToString().Should().Contain("error=invalid");
    }

    [Test]
    public async Task Login_AfterDeactivation_ShouldBeRejected()
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = true });

        var userId = await RegisterAndConfirmAsync(client, "deact-login@example.com", "Password123");

        // Deactivate via direct DB access (fixture): set PlayerProfile.IsDeleted = true.
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
            var profile = db.PlayerProfiles.Single(p => p.UserId == userId);
            profile.Deactivate();
            await db.SaveChangesAsync();
        }

        // Login is rejected at the login endpoint (deactivated) — no cookie issued.
        var loginResponse = await PostLoginAsync(client, "deact-login@example.com", "Password123");
        loginResponse.StatusCode.Should().Be(HttpStatusCode.Redirect);
        loginResponse.Headers.Location!.ToString().Should().Contain("error=invalid");
    }

    [Test]
    public async Task Register_DuplicateEmail_ShouldConflict()
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = true });

        await client.PostAsJsonAsync("/register", new
        {
            email = "eve@example.com",
            password = "Password123",
            displayName = "Eve"
        });

        var duplicate = await client.PostAsJsonAsync("/register", new
        {
            email = "eve@example.com",
            password = "Password123",
            displayName = "Eve2"
        });
        duplicate.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    private async Task<TokenResponse> CompleteAuthorizationCodeFlowAsync(HttpClient client, string email, string password)
    {
        // 1. Login via cookie (with anti-forgery token).
        await LoginAsync(client, email, password);

        // 2. Authorize with PKCE → get code.
        var (verifier, challenge) = GeneratePkce();
        var redirectUri = "http://localhost:5200/signin-oidc";
        var authorizeResponse = await client.GetAsync(
            $"/connect/authorize?client_id=user-bff&redirect_uri={Uri.EscapeDataString(redirectUri)}&response_type=code&scope=openid%20profile%20offline_access&code_challenge={challenge}&code_challenge_method=S256");
        authorizeResponse.StatusCode.Should().Be(HttpStatusCode.Redirect);
        var location = authorizeResponse.Headers.Location!.ToString();
        var code = ExtractCode(location);

        // 3. Exchange code for token.
        var tokenResponse = await client.PostAsync("/connect/token", new FormUrlEncodedContent(
        [
            new KeyValuePair<string, string>("grant_type", "authorization_code"),
            new KeyValuePair<string, string>("code", code),
            new KeyValuePair<string, string>("redirect_uri", redirectUri),
            new KeyValuePair<string, string>("client_id", "user-bff"),
            new KeyValuePair<string, string>("client_secret", "dev-secret-change-me"),
            new KeyValuePair<string, string>("code_verifier", verifier)
        ]));
        tokenResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var tokenBody = await tokenResponse.Content.ReadFromJsonAsync<TokenResponse>();
        return tokenBody!;
    }

    private static string ExtractCode(string location)
    {
        var uri = new Uri(location);
        var query = System.Web.HttpUtility.ParseQueryString(uri.Query);
        return query["code"]!;
    }

    private static string[] DecodeJwtScopes(string accessToken)
    {
        var json = DecodeJwtPayload(accessToken);
        using var doc = System.Text.Json.JsonDocument.Parse(json);
        var scope = doc.RootElement.GetProperty("scope").GetString() ?? string.Empty;
        return scope.Split(' ', StringSplitOptions.RemoveEmptyEntries);
    }

    private static string DecodeJwtPayload(string accessToken)
    {
        // JWT = header.payload.signature. Payload is base64url-encoded JSON.
        var payload = accessToken.Split('.')[1];
        payload = payload.Replace('-', '+').Replace('_', '/');
        switch (payload.Length % 4)
        {
            case 2: payload += "=="; break;
            case 3: payload += "="; break;
        }
        return Encoding.UTF8.GetString(Convert.FromBase64String(payload));
    }

    private static (string Verifier, string Challenge) GeneratePkce()
    {
        var verifier = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
        var challengeBytes = SHA256.HashData(Encoding.ASCII.GetBytes(verifier));
        var challenge = Convert.ToBase64String(challengeBytes)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
        return (verifier, challenge);
    }

    private async Task SeedClientAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var manager = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();
        var scopeManager = scope.ServiceProvider.GetRequiredService<IOpenIddictScopeManager>();

        foreach (var scopeName in new[] { "openid", "profile", "offline_access" })
        {
            if (await scopeManager.FindByNameAsync(scopeName) is null)
            {
                await scopeManager.CreateAsync(new OpenIddictScopeDescriptor
                {
                    Name = scopeName,
                    DisplayName = scopeName
                });
            }
        }

        if (await manager.FindByClientIdAsync("user-bff") is not null)
        {
            return;
        }

        await manager.CreateAsync(new OpenIddictApplicationDescriptor
        {
            ClientId = "user-bff",
            ClientSecret = "dev-secret-change-me",
            ClientType = OpenIddictConstants.ClientTypes.Confidential,
            ConsentType = OpenIddictConstants.ConsentTypes.Explicit,
            DisplayName = "user-bff",
            RedirectUris = { new Uri("http://localhost:5200/signin-oidc") },
            Permissions =
            {
                OpenIddictConstants.Permissions.Endpoints.Authorization,
                OpenIddictConstants.Permissions.Endpoints.Token,
                OpenIddictConstants.Permissions.Endpoints.Revocation,
                OpenIddictConstants.Permissions.GrantTypes.AuthorizationCode,
                OpenIddictConstants.Permissions.GrantTypes.RefreshToken,
                OpenIddictConstants.Permissions.ResponseTypes.Code,
                "scp:openid",
                "scp:profile",
                "scp:offline_access"
            },
            Requirements =
            {
                OpenIddictConstants.Requirements.Features.ProofKeyForCodeExchange
            }
        });
    }

    private async Task<Guid> RegisterAndConfirmAsync(HttpClient client, string email, string password)
    {
        var registerResponse = await client.PostAsJsonAsync("/register", new
        {
            email,
            password,
            displayName = "Player"
        });
        registerResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await registerResponse.Content.ReadFromJsonAsync<RegisterResponse>();
        var userId = body!.userId;

        var token = await GetConfirmationTokenAsync(userId);
        var confirmResponse = await client.PostAsJsonAsync("/confirm-email", new
        {
            userId,
            token
        });
        confirmResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        return userId;
    }

    private async Task<string> GetConfirmationTokenAsync(Guid userId)
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<Microsoft.AspNetCore.Identity.UserManager<Microsoft.AspNetCore.Identity.IdentityUser<Guid>>>();
        var user = await userManager.FindByIdAsync(userId.ToString());
        user.Should().NotBeNull();
        return await userManager.GenerateEmailConfirmationTokenAsync(user!);
    }

    /// <summary>
    /// Performs the login POST with a valid anti-forgery token: GET /login to obtain the
    /// token + cookie, then POST the form with the token.
    /// </summary>
    private async Task LoginAsync(HttpClient client, string email, string password)
    {
        var loginResponse = await PostLoginAsync(client, email, password);
        loginResponse.StatusCode.Should().Be(HttpStatusCode.Redirect);
    }

    /// <summary>POSTs /login with a valid anti-forgery token, returning the raw response.</summary>
    private async Task<HttpResponseMessage> PostLoginAsync(HttpClient client, string email, string password)
    {
        // GET /login → obtain anti-forgery cookie + token from the form.
        var getResponse = await client.GetAsync("/login");
        getResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var html = await getResponse.Content.ReadAsStringAsync();
        var token = ExtractAntiforgeryToken(html);

        return await client.PostAsync("/login", new FormUrlEncodedContent(
        [
            new KeyValuePair<string, string>("email", email),
            new KeyValuePair<string, string>("password", password),
            new KeyValuePair<string, string>("returnUrl", "/"),
            new KeyValuePair<string, string>("__RequestVerificationToken", token)
        ]));
    }

    private static string ExtractAntiforgeryToken(string html)
    {
        const string marker = "name=\"__RequestVerificationToken\" value=\"";
        var start = html.IndexOf(marker, StringComparison.Ordinal);
        start.Should().BeGreaterThanOrEqualTo(0, "the login form should contain an anti-forgery token");
        start += marker.Length;
        var end = html.IndexOf('"', start);
        return html[start..end];
    }

    private sealed record RegisterResponse(Guid userId);
    private sealed record TokenResponse(string access_token, string? refresh_token);
}
