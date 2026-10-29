using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using Platform.Shared.Security;
using Platform.Shared.Testing;
using Testcontainers.PostgreSql;
using Testcontainers.Redis;
using TurnBasedGame.IdentityService.Infrastructure.Auth;
using TurnBasedGame.IdentityService.Infrastructure.Data;

namespace TurnBasedGame.IdentityService.Integration.Tests;

/// <summary>
/// Shared harness for identity HTTP integration tests: boots the real app via
/// <see cref="WebApplicationFactory{TEntryPoint}"/> against a Testcontainers PostgreSQL
/// instance, and exposes the auth helpers (register/confirm, Authorization Code + PKCE,
/// admin-role assignment) that the full HTTP flow needs. Tests derive from this and talk
/// to the service only over HTTP — exactly as a BFF would.
/// </summary>
public abstract class IdentityIntegrationTestBase
{
    private const string ClientSecret = "dev-secret-change-me";

    protected PostgreSqlContainer Container { get; private set; } = null!;
    private RedisContainer _redis = null!;
    protected WebApplicationFactory<Program> Factory { get; private set; } = null!;

    [OneTimeSetUp]
    public async Task BaseOneTimeSetUp()
    {
        Container = new PostgreSqlBuilder("postgres:16-alpine")
            .WithDatabase("identity_service")
            .WithUsername("identity_service_user")
            .WithPassword("test")
            .Build();
        _redis = new RedisBuilder("redis:7-alpine").Build();

        await Task.WhenAll(Container.StartAsync(), _redis.StartAsync());

        Factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Testing");
                builder.UseSetting("ConnectionStrings:Default", Container.GetConnectionString());
                builder.UseSetting("ConnectionStrings:redis", _redis.GetConnectionString());
                builder.UseSetting("RabbitMQ:Host", "localhost");

                // No broker runs here, so the bus's connection retries are expected noise.
                builder.ConfigureLogging(logging => logging.AddPlatformTestLogging("MassTransit"));
                builder.ConfigureTestServices(ConfigureTestServices);
            });

        // Starting the app applies the migrations and seeds the BFF clients (OpenIddictClientSeeder), as in production.
        _ = Factory.Server;
    }

    [OneTimeTearDown]
    public async Task BaseOneTimeTearDown()
    {
        if (Factory is not null)
        {
            await Factory.DisposeAsync();
        }

        if (Container is not null)
        {
            await Container.DisposeAsync();
        }

        if (_redis is not null)
        {
            await _redis.DisposeAsync();
        }
    }

    /// <summary>
    /// Replaces services of the real app for one fixture (e.g. an external dependency with a substitute).
    /// Runs after the app's own registrations.
    /// </summary>
    protected virtual void ConfigureTestServices(IServiceCollection services)
    {
    }

    /// <summary>A cookie-carrying client with auto-redirect disabled (so redirects are asserted).</summary>
    protected HttpClient CreateClient() =>
        Factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = true });

    /// <summary>Unique email per call so tests sharing one container never collide.</summary>
    protected static string UniqueEmail(string prefix) => $"{prefix}-{Guid.NewGuid():N}@test.com";

    /// <summary>Registers + confirms a player over HTTP; returns the Identity userId.</summary>
    protected async Task<Guid> RegisterAndConfirmAsync(HttpClient client, string email, string password = "Password123", string displayName = "Player")
    {
        var registerResponse = await client.PostAsJsonAsync("/register", new { email, password, displayName });
        registerResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await registerResponse.Content.ReadFromJsonAsync<RegisterResponse>();
        var userId = body!.userId;

        var token = await GetConfirmationTokenAsync(userId);
        var confirmResponse = await client.PostAsJsonAsync("/confirm-email", new { userId, token });
        confirmResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        return userId;
    }

    /// <summary>
    /// Signs in and runs the authorization request of a BFF client (PKCE); returns the authorize response — a
    /// redirect to the client carrying either the code or the error — and the PKCE verifier.
    /// </summary>
    protected async Task<(HttpResponseMessage Response, string Verifier)> AuthorizeAsync(
        HttpClient client, string email, BffClient bff, string password = "Password123")
    {
        await LoginAsync(client, email, password);

        var (verifier, challenge) = GeneratePkce();
        var response = await client.GetAsync(
            $"/connect/authorize?client_id={bff.ClientId}&redirect_uri={Uri.EscapeDataString(bff.RedirectUri)}&response_type=code&scope={Uri.EscapeDataString(bff.Scope)}&code_challenge={challenge}&code_challenge_method=S256");
        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        return (response, verifier);
    }

    /// <summary>Full Authorization Code + PKCE flow through the real endpoints (the player app unless
    /// <paramref name="bff"/> says otherwise); returns the token pair.</summary>
    protected async Task<TokenResponse> CompleteAuthorizationCodeFlowAsync(
        HttpClient client, string email, string password = "Password123", BffClient? bff = null)
    {
        bff ??= BffClient.User;
        var (authorize, verifier) = await AuthorizeAsync(client, email, bff, password);
        var code = ExtractCode(authorize.Headers.Location!.ToString());

        var tokenResponse = await client.PostAsync("/connect/token", new FormUrlEncodedContent(
        [
            new KeyValuePair<string, string>("grant_type", "authorization_code"),
            new KeyValuePair<string, string>("code", code),
            new KeyValuePair<string, string>("redirect_uri", bff.RedirectUri),
            new KeyValuePair<string, string>("client_id", bff.ClientId),
            new KeyValuePair<string, string>("client_secret", ClientSecret),
            new KeyValuePair<string, string>("code_verifier", verifier)
        ]));
        tokenResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await tokenResponse.Content.ReadFromJsonAsync<TokenResponse>())!;
    }

    /// <summary>The refresh grant of a BFF client (the player app unless <paramref name="bff"/> says otherwise).</summary>
    protected static Task<HttpResponseMessage> RefreshAsync(HttpClient client, string refreshToken, BffClient? bff = null)
        => client.PostAsync("/connect/token", new FormUrlEncodedContent(
        [
            new KeyValuePair<string, string>("grant_type", "refresh_token"),
            new KeyValuePair<string, string>("refresh_token", refreshToken),
            new KeyValuePair<string, string>("client_id", (bff ?? BffClient.User).ClientId),
            new KeyValuePair<string, string>("client_secret", ClientSecret)
        ]));

    /// <summary>
    /// Registers + confirms a player and returns an access token: an admin signs in through the admin app (the
    /// player app never grants admin rights).
    /// </summary>
    protected async Task<string> RegisterConfirmAndGetTokenAsync(HttpClient client, string email, bool admin = false)
    {
        var userId = await RegisterAndConfirmAsync(client, email);
        if (admin)
        {
            await AssignAdminRoleAsync(userId);
        }

        var token = await CompleteAuthorizationCodeFlowAsync(client, email, bff: admin ? BffClient.Admin : BffClient.User);
        return token.access_token;
    }

    protected async Task AssignAdminRoleAsync(Guid userId)
    {
        using var scope = Factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser<Guid>>>();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
        if (!await roleManager.RoleExistsAsync(AccountRoles.Admin))
        {
            await roleManager.CreateAsync(new IdentityRole<Guid>(AccountRoles.Admin));
        }

        var user = await userManager.FindByIdAsync(userId.ToString());
        await userManager.AddToRoleAsync(user!, AccountRoles.Admin);
    }

    protected async Task RemoveAdminRoleAsync(Guid userId)
    {
        using var scope = Factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser<Guid>>>();
        var user = await userManager.FindByIdAsync(userId.ToString());
        await userManager.RemoveFromRoleAsync(user!, AccountRoles.Admin);
    }

    /// <summary>The ban/get-by-id routes key on PlayerProfile.Id, not the Identity userId.</summary>
    protected async Task<Guid> GetProfileIdByUserIdAsync(Guid userId)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        return db.PlayerProfiles.Single(p => p.UserId == userId).Id;
    }

    protected static HttpRequestMessage Bearer(HttpMethod method, string path, string accessToken, object? json = null)
    {
        var request = new HttpRequestMessage(method, path)
        {
            Headers = { Authorization = new AuthenticationHeaderValue("Bearer", accessToken) }
        };
        if (json is not null)
        {
            request.Content = JsonContent.Create(json);
        }

        return request;
    }

    private async Task<string> GetConfirmationTokenAsync(Guid userId)
    {
        using var scope = Factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser<Guid>>>();
        var user = await userManager.FindByIdAsync(userId.ToString());
        user.Should().NotBeNull();
        return await userManager.GenerateEmailConfirmationTokenAsync(user!);
    }

    private async Task LoginAsync(HttpClient client, string email, string password)
    {
        var loginResponse = await PostLoginAsync(client, email, password);
        loginResponse.StatusCode.Should().Be(HttpStatusCode.Redirect);
    }

    protected async Task<HttpResponseMessage> PostLoginAsync(HttpClient client, string email, string password)
    {
        var getResponse = await client.GetAsync("/login");
        getResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var token = ExtractAntiforgeryToken(await getResponse.Content.ReadAsStringAsync());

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

    private static string ExtractCode(string location)
    {
        var query = System.Web.HttpUtility.ParseQueryString(new Uri(location).Query);
        return query["code"]!;
    }

    protected static string[] DecodeJwtScopes(string accessToken)
    {
        var payload = accessToken.Split('.')[1];
        payload = payload.Replace('-', '+').Replace('_', '/');
        payload += (payload.Length % 4) switch { 2 => "==", 3 => "=", _ => string.Empty };
        var json = Encoding.UTF8.GetString(Convert.FromBase64String(payload));
        using var doc = System.Text.Json.JsonDocument.Parse(json);
        var scope = doc.RootElement.GetProperty("scope").GetString() ?? string.Empty;
        return scope.Split(' ', StringSplitOptions.RemoveEmptyEntries);
    }

    private static (string Verifier, string Challenge) GeneratePkce()
    {
        var verifier = Base64Url(RandomNumberGenerator.GetBytes(32));
        var challenge = Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        return (verifier, challenge);
    }

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    /// <summary>The two BFF clients the app seeds (OpenIddictClientSeeder): the player app and the admin app.</summary>
    protected sealed record BffClient(string ClientId, string RedirectUri, string Scope)
    {
        public static readonly BffClient User =
            new("user-bff", "http://localhost:5200/signin-oidc", "openid profile offline_access");

        public static readonly BffClient Admin =
            new("admin-bff", "http://localhost:5300/signin-oidc", $"openid profile offline_access {PlatformAdminRequirement.RequiredScope}");
    }

    protected sealed record RegisterResponse(Guid userId);
    protected sealed record TokenResponse(string access_token, string? refresh_token);

    /// <summary>A token endpoint error (RFC 6749 §5.2).</summary>
    protected sealed record TokenErrorResponse(string error, string? error_description);
}
