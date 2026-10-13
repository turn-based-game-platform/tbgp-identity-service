using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using Testcontainers.PostgreSql;
using TurnBasedGame.IdentityService.Infrastructure.Data;

namespace TurnBasedGame.IdentityService.Integration.Tests;

/// <summary>
/// End-to-end auth flow over real HTTP (WebApplicationFactory + Testcontainers PostgreSQL):
/// register → confirm email → login (password grant) → ban → login rejected.
/// </summary>
[TestFixture]
public sealed class AuthFlowTests
{
    private PostgreSqlContainer _container = null!;
    private WebApplicationFactory<Program> _factory = null!;

    [OneTimeSetUp]
    public async Task OneTimeSetUp()
    {
        _container = new PostgreSqlBuilder()
            .WithImage("postgres:16-alpine")
            .WithDatabase("identity_service")
            .WithUsername("identity_service_user")
            .WithPassword("test")
            .Build();

        await _container.StartAsync();

        _factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Development");
                builder.ConfigureAppConfiguration((_, cfg) =>
                {
                    cfg.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["ConnectionStrings:Default"] = _container.GetConnectionString()
                    });
                });
            });

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        await db.Database.EnsureCreatedAsync();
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
        var client = _factory.CreateClient();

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

        // 2. Confirm email (token is logged by the stub; read it from the DB-backed user manager)
        var confirmToken = await GetConfirmationTokenAsync(registerBody!.userId);
        var confirmResponse = await client.PostAsJsonAsync("/confirm-email", new
        {
            userId = registerBody.userId,
            token = confirmToken
        });
        confirmResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        // 3. Login (password grant)
        var tokenResponse = await client.PostAsync("/connect/token", new FormUrlEncodedContent(
        [
            new KeyValuePair<string, string>("grant_type", "password"),
            new KeyValuePair<string, string>("username", "alice@example.com"),
            new KeyValuePair<string, string>("password", "Password123")
        ]));
        tokenResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var tokenBody = await tokenResponse.Content.ReadFromJsonAsync<TokenResponse>();
        tokenBody.Should().NotBeNull();
        tokenBody!.access_token.Should().NotBeNullOrEmpty();
    }

    [Test]
    public async Task Login_WithoutConfirmation_ShouldBeRejected()
    {
        var client = _factory.CreateClient();

        await client.PostAsJsonAsync("/register", new
        {
            email = "bob@example.com",
            password = "Password123",
            displayName = "Bob"
        });

        var tokenResponse = await client.PostAsync("/connect/token", new FormUrlEncodedContent(
        [
            new KeyValuePair<string, string>("grant_type", "password"),
            new KeyValuePair<string, string>("username", "bob@example.com"),
            new KeyValuePair<string, string>("password", "Password123")
        ]));
        tokenResponse.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Test]
    public async Task Login_WithWrongPassword_ShouldBeRejected()
    {
        var client = _factory.CreateClient();

        await RegisterAndConfirmAsync(client, "carol@example.com", "Password123");

        var tokenResponse = await client.PostAsync("/connect/token", new FormUrlEncodedContent(
        [
            new KeyValuePair<string, string>("grant_type", "password"),
            new KeyValuePair<string, string>("username", "carol@example.com"),
            new KeyValuePair<string, string>("password", "WrongPassword")
        ]));
        tokenResponse.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Test]
    public async Task Login_AfterBan_ShouldBeRejected()
    {
        var client = _factory.CreateClient();

        var userId = await RegisterAndConfirmAsync(client, "dave@example.com", "Password123");

        // Ban via direct DB access (fixture): set PlayerProfile.IsBanned = true.
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
            var profile = db.PlayerProfiles.Single(p => p.UserId == userId);
            profile.Ban(Guid.CreateVersion7(), "Griefing");
            await db.SaveChangesAsync();
        }

        var tokenResponse = await client.PostAsync("/connect/token", new FormUrlEncodedContent(
        [
            new KeyValuePair<string, string>("grant_type", "password"),
            new KeyValuePair<string, string>("username", "dave@example.com"),
            new KeyValuePair<string, string>("password", "Password123")
        ]));
        tokenResponse.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Test]
    public async Task Register_DuplicateEmail_ShouldConflict()
    {
        var client = _factory.CreateClient();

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

    private sealed record RegisterResponse(Guid userId);
    private sealed record TokenResponse(string access_token);
}