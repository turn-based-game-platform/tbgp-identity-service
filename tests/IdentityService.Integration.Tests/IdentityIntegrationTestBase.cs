using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using FluentAssertions;
using MassTransit.EntityFrameworkCoreIntegration;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using Platform.Shared.Contracts;
using Platform.Shared.Kernel.Serialization;
using Platform.Shared.Security;
using Platform.Shared.Testing;
using Quartz;
using TurnBasedGame.IdentityService.Domain.Entities;
using TurnBasedGame.IdentityService.Infrastructure.Auth;
using TurnBasedGame.IdentityService.Infrastructure.Data;
using TurnBasedGame.IdentityService.Infrastructure.Messaging;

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

    /// <summary>The password of every account a test makes, the run's owner's too — as long as the rule asks.</summary>
    protected const string Password = "a-test-passphrase";

    /// <summary>The run's key that signs the tokens (an RSA private key in PEM).</summary>
    protected static readonly string SigningKey = NewRsaKey();

    /// <summary>The run's key that encrypts the codes and the refresh tokens.</summary>
    protected static readonly string EncryptionKey = NewRsaKey();

    /// <summary>The run's certificate of the Data Protection key ring and its private key.</summary>
    protected static readonly (string Certificate, string Key) KeyRingCertificate = NewCertificate("CN=identity-service key ring");

    private static string NewRsaKey()
    {
        using var rsa = RSA.Create(2048);
        return rsa.ExportRSAPrivateKeyPem();
    }

    /// <summary>A self-signed certificate and its RSA private key, both in PEM.</summary>
    protected static (string Certificate, string Key) NewCertificate(string subject)
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest(subject, rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddYears(1));
        return (certificate.ExportCertificatePem(), rsa.ExportRSAPrivateKeyPem());
    }

    /// <summary>The service's database in the tests.</summary>
    public const string DatabaseName = "identity_service";

    // The run's shared containers, or a fixture's own when it tests the platform before anything is seeded.
    private ServiceTestContainers _containers = null!;
    private ServiceTestContainers? _ownContainers;
    protected WebApplicationFactory<Program> Factory { get; private set; } = null!;

    /// <summary>The email provider's stub the service sends to (its answers are the repository's mappings).</summary>
    protected ResendStub EmailProvider { get; private set; } = null!;

    /// <summary>The object storage the service keeps its avatars in.</summary>
    protected static TestObjectStorage ObjectStorage => SharedTestInfrastructure.ObjectStorage;

    /// <summary>
    /// Whether the fixture tests the platform before anything is seeded — the first owner's seed: it gets a database and a
    /// Redis of its own, empty, while every other fixture shares the run's.
    /// </summary>
    protected virtual bool OnAnUnseededPlatform => false;

    [OneTimeSetUp]
    public async Task BaseOneTimeSetUp()
    {
        _ownContainers = OnAnUnseededPlatform ? await ServiceTestContainers.StartAsync(DatabaseName) : null;
        _containers = _ownContainers ?? SharedTestInfrastructure.Containers;
        EmailProvider = new ResendStub();

        Factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                // No broker here, so the outbox messages stay in the database, where the tests read the confirmation emails.
                builder.UsePlatformTestHost(_containers.ConnectionString, _containers.RedisConnectionString);

                // The object storage: the platform's own (Garage); the service makes its bucket at start.
                ObjectStorage.ApplyTo(builder);

                // Where a sign-in without a return address lands (the player app), and this service's own public address —
                // the test server's, local and plain http: the deployment's environment.
                builder.UseSetting("Auth:DefaultReturnUrl", "http://localhost:5200/");
                builder.UseSetting("Auth:PublicAddress", Origin);

                // The keys of the tokens, made for this run in memory.
                builder.UseSetting("Auth:Keys:Signing", SigningKey);
                builder.UseSetting("Auth:Keys:Encryption", EncryptionKey);

                // The certificate the Data Protection keys are encrypted under in the database, made for this run in memory.
                builder.UseSetting("DataProtection:Certificate", KeyRingCertificate.Certificate);
                builder.UseSetting("DataProtection:CertificateKey", KeyRingCertificate.Key);

                // The brand on the account pages.
                builder.UseSetting("Branding:Name", "Test Platform");

                // The email provider: its stub, with the key the stub accepts.
                builder.UseSetting("Resend:ApiUrl", EmailProvider.Url);
                builder.UseSetting("Resend:ApiKey", ResendStub.ApiKey);
                builder.UseSetting("Resend:SenderName", "Platform");
                builder.UseSetting("Resend:SenderEmail", "noreply@stub.invalid");

                // The BFFs' clients, as the environment names them (the BFFs read the same values).
                builder.UseSetting("Clients:UserBff:RedirectUri", BffClient.User.RedirectUri);
                builder.UseSetting("Clients:UserBff:PostLogoutRedirectUri", BffClient.User.PostLogoutRedirectUri);
                builder.UseSetting("Clients:UserBff:ClientSecret", ClientSecret);
                builder.UseSetting("Clients:AdminBff:RedirectUri", BffClient.Admin.RedirectUri);
                builder.UseSetting("Clients:AdminBff:PostLogoutRedirectUri", BffClient.Admin.PostLogoutRedirectUri);
                builder.UseSetting("Clients:AdminBff:ClientSecret", ClientSecret);

                // The clients of a fixture share one address unless a test gives them their own, so the attempt
                // limits are out of the way here; their own fixture proves them (SignInProtectionTests).
                builder.UseSetting("Auth:SignInLimit:PermitLimit", "10000");
                builder.UseSetting("Auth:RegistrationLimit:PermitLimit", "10000");
                ConfigureSettings(builder);

                builder.ConfigureTestServices(services =>
                {
                    // A test server has no connection: every request comes from the loopback, as a local client's would,
                    // unless a test names an address of its own (the filter added second runs after the first).
                    services.AddPlatformTestRemoteAddress(IPAddress.Loopback);
                    services.AddSingleton<IStartupFilter, ClientAddressFromHeader>();

                    // The scheduler is built but not started. Quartz reads the container's clock, so a test that moves its
                    // clock past a job's schedule would have the job run by itself, beside the test; a test runs a job's
                    // command itself, and one that needs the scheduler running starts it (TokenPruningTests).
                    services.ConfigureAll<QuartzHostedServiceOptions>(options => options.AutoStart = false);
                    ConfigureTestServices(services);
                });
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

        if (_ownContainers is not null)
        {
            await _ownContainers.DisposeAsync();
        }

        EmailProvider?.Dispose();
    }

    /// <summary>
    /// Replaces services of the real app for one fixture (e.g. an external dependency with a substitute).
    /// Runs after the app's own registrations.
    /// </summary>
    protected virtual void ConfigureTestServices(IServiceCollection services)
    {
    }

    /// <summary>Overrides settings of the real app for one fixture. Runs after the harness's own settings.</summary>
    protected virtual void ConfigureSettings(IWebHostBuilder builder)
    {
    }

    // The run's owner. The fixtures share one database, which holds one owner: every fixture that needs the owner names
    // this one (ConfigureTheRunsOwner) — the first of them to start seeds it, the others find it there.
    protected static readonly string OwnerEmail = UniqueEmail("owner");
    protected const string OwnerNickname = "platform-owner";

    /// <summary>Names the run's owner in the <c>Owner</c> section, as the deployment's environment would.</summary>
    protected static void ConfigureTheRunsOwner(IWebHostBuilder builder)
    {
        builder.UseSetting("Owner:Email", OwnerEmail);
        builder.UseSetting("Owner:Password", Password);
        builder.UseSetting("Owner:Nickname", OwnerNickname);
    }

    // The run's owner's device: one for the run, its key added once to each database the owner is seeded in (the run's, or
    // a fixture's own).
    private static readonly SoftwareAuthenticator OwnerDevice = new();

    /// <summary>
    /// The run's owner's access token through the admin app, as the admin SPA would hold it: signed in with the owner's key,
    /// added first if this database's owner has none of it.
    /// </summary>
    protected async Task<string> OwnerTokenAsync()
    {
        var client = CreateClient();
        var ownerId = await AccountIdAsync(OwnerEmail);
        using (var scope = Factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser<Guid>>>();
            if (await users.GetPasskeyAsync((await users.FindByIdAsync(ownerId.ToString()))!, OwnerDevice.CredentialId) is null)
            {
                await LoginAsync(client, OwnerEmail, Password);
                (await AddPasskeyAsync(client, OwnerEmail, OwnerDevice)).StatusCode.Should().Be(HttpStatusCode.Redirect);
            }
        }

        (await SignInWithPasskeyAsync(client, OwnerDevice, ownerId)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        return (await TokensOfSignInAsync(client, BffClient.Admin)).access_token;
    }

    /// <summary>
    /// The admin app's tokens of an account with admin rights and no key yet, as such an admin gets them: signed in with the
    /// password, a first key added by the emailed link, then signed in with it — the admin app takes no other sign-in.
    /// </summary>
    protected async Task<TokenResponse> AdminTokensAsync(HttpClient client, string email)
    {
        await LoginAsync(client, email, Password);
        using var device = new SoftwareAuthenticator();
        (await AddPasskeyAsync(client, email, device)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        (await SignInWithPasskeyAsync(client, device, await AccountIdAsync(email))).StatusCode.Should().Be(HttpStatusCode.Redirect);
        return await TokensOfSignInAsync(client, BffClient.Admin);
    }

    /// <summary>The id of the account an address signs in.</summary>
    protected async Task<Guid> AccountIdAsync(string email)
    {
        using var scope = Factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser<Guid>>>();
        return (await users.FindByEmailAsync(email))!.Id;
    }

    /// <summary>
    /// A cookie-carrying client with auto-redirect disabled (so redirects are asserted), connecting from
    /// <paramref name="clientAddress"/> when given, from the loopback otherwise.
    /// </summary>
    protected HttpClient CreateClient(string? clientAddress = null)
    {
        var client = Factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = true });
        if (clientAddress is not null)
        {
            client.DefaultRequestHeaders.Add(ClientAddressFromHeader.Header, clientAddress);
        }

        return client;
    }

    /// <summary>Gives a request the client address a test chose.</summary>
    private sealed class ClientAddressFromHeader : IStartupFilter
    {
        public const string Header = "X-Test-Client-Address";

        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, nextMiddleware) =>
            {
                if (context.Request.Headers.TryGetValue(Header, out var address))
                {
                    context.Connection.RemoteIpAddress = IPAddress.Parse(address.ToString());
                }

                return nextMiddleware(context);
            });
            next(app);
        };
    }

    /// <summary>Unique email per call so tests sharing one container never collide.</summary>
    protected static string UniqueEmail(string prefix) => $"{prefix}-{Guid.NewGuid():N}@test.com";

    /// <summary>A unique nickname — a nickname is one account's, whatever its case.</summary>
    protected static string UniqueNickname(string prefix = "player") => $"{prefix}-{Guid.NewGuid():N}";

    /// <summary>
    /// Registers a player through the registration page (a unique nickname unless <paramref name="nickname"/> gives one)
    /// and confirms through the link of the email it queued; returns the account's id — its player's too.
    /// </summary>
    protected async Task<Guid> RegisterAndConfirmAsync(HttpClient client, string email, string password = Password, string? nickname = null)
    {
        var register = await RegisterAsync(client, email, password, nickname);
        register.StatusCode.Should().Be(HttpStatusCode.Redirect, await register.Content.ReadAsStringAsync());

        var confirmation = (await QueuedConfirmationEmailsAsync(email)).Single();
        var confirm = await client.GetAsync(confirmation.Link);
        confirm.StatusCode.Should().Be(HttpStatusCode.Redirect, await confirm.Content.ReadAsStringAsync());

        return confirmation.UserId;
    }

    /// <summary>
    /// Submits the registration page (with its anti-forgery token) — under a unique nickname unless
    /// <paramref name="nickname"/> gives one.
    /// </summary>
    protected Task<HttpResponseMessage> RegisterAsync(
        HttpClient client, string email, string password = Password, string? nickname = null, string? returnUrl = null)
        => SubmitFormAsync(client, "/register", "/register",
            ("email", email), ("password", password), ("nickname", nickname ?? UniqueNickname()), ("returnUrl", returnUrl));

    /// <summary>
    /// Opens a page as a browser would (which sets the anti-forgery cookie), then posts its form to
    /// <paramref name="action"/> with the page's anti-forgery token and the given fields (a null field is left out).
    /// </summary>
    protected static async Task<HttpResponseMessage> SubmitFormAsync(
        HttpClient client, string page, string action, params (string Name, string? Value)[] fields)
    {
        return await PostFormAsync(client, action, await AntiforgeryTokenOfAsync(client, page), fields);
    }

    /// <summary>
    /// Opens a page as a browser would, then posts its form twice at once with the page's one anti-forgery token — its
    /// button pressed twice.
    /// </summary>
    protected static async Task<HttpResponseMessage[]> SubmitFormTwiceAtOnceAsync(
        HttpClient client, string page, string action, params (string Name, string? Value)[] fields)
    {
        var token = await AntiforgeryTokenOfAsync(client, page);
        return await Task.WhenAll(PostFormAsync(client, action, token, fields), PostFormAsync(client, action, token, fields));
    }

    private static async Task<string> AntiforgeryTokenOfAsync(HttpClient client, string page)
    {
        var pageResponse = await client.GetAsync(page);
        pageResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        return ExtractAntiforgeryToken(await pageResponse.Content.ReadAsStringAsync());
    }

    private static async Task<HttpResponseMessage> PostFormAsync(
        HttpClient client, string action, string token, (string Name, string? Value)[] fields)
    {
        // A browser names the page's origin on every form it posts; a passkey's ceremony checks it.
        using var post = new HttpRequestMessage(HttpMethod.Post, action)
        {
            Content = new FormUrlEncodedContent(
                fields.Where(f => f.Value is not null)
                    .Select(f => new KeyValuePair<string, string>(f.Name, f.Value!))
                    .Append(new KeyValuePair<string, string>("__RequestVerificationToken", token))),
            Headers = { { "Origin", Origin } }
        };
        return await client.SendAsync(post);
    }

    /// <summary>The origin of this service's pages in the tests — its public address.</summary>
    protected const string Origin = "http://localhost";

    /// <summary>
    /// The answers of one emailed link posted twice at once: one carried it out (a redirect), the other is the page of a
    /// link that does not work (400) — never a failure of the server.
    /// </summary>
    protected static async Task ShouldBeOneDoneTheOtherSpentAsync(IReadOnlyList<HttpResponseMessage> answers)
    {
        var pages = await Task.WhenAll(answers.Select(answer => answer.Content.ReadAsStringAsync()));
        var seen = string.Join(" | ", answers.Select((answer, i) => $"{(int)answer.StatusCode} {pages[i][..Math.Min(300, pages[i].Length)]}"));
        answers.Should().ContainSingle(answer => answer.StatusCode == HttpStatusCode.Redirect, seen);
        var spent = answers.ToList().FindIndex(answer => answer.StatusCode != HttpStatusCode.Redirect);
        answers[spent].StatusCode.Should().Be(HttpStatusCode.BadRequest, seen);
        pages[spent].Should().Contain("This link does not work");
    }

    /// <summary>
    /// Adds a passkey to the account <paramref name="client"/> is signed in here with, as a person would: asks for the
    /// link, opens the emailed link, has <paramref name="device"/> make the key for the options the page fetches, and posts
    /// it. Returns the last response — a redirect to the security page when the key was added.
    /// </summary>
    protected async Task<HttpResponseMessage> AddPasskeyAsync(
        HttpClient client, string email, SoftwareAuthenticator device, string? name = null, string origin = Origin)
    {
        (await SubmitFormAsync(client, "/account/security", "/account/security/passkeys/ask-to-add"))
            .StatusCode.Should().Be(HttpStatusCode.Redirect);
        return await AddPasskeyByLinkAsync(client, (await QueuedPasskeyAdditionsAsync(email))[^1], device, name, origin);
    }

    /// <summary>Opens an emailed link to add a passkey, has <paramref name="device"/> make the key, and posts it.</summary>
    protected static async Task<HttpResponseMessage> AddPasskeyByLinkAsync(
        HttpClient client, string link, SoftwareAuthenticator device, string? name = null, string origin = Origin)
    {
        var token = System.Web.HttpUtility.ParseQueryString(new Uri(new Uri(Origin), link).Query)["token"];
        var options = await SubmitFormAsync(client, link, "/account/security/passkeys/creation-options", ("token", token));
        options.StatusCode.Should().Be(HttpStatusCode.OK, await options.Content.ReadAsStringAsync());
        var credential = device.Create(await options.Content.ReadAsStringAsync(), origin);
        return await SubmitFormAsync(client, link, "/account/security/passkeys/add",
            ("token", token), ("name", name), ("credentialJson", credential));
    }

    /// <summary>The links to add a passkey emailed to an address, oldest first — each relative to this service.</summary>
    protected async Task<IReadOnlyList<string>> QueuedPasskeyAdditionsAsync(string email) =>
        [.. (await OutboxEventsAsync<PasskeyAdditionRequestedEvent>())
            .Where(message => message.Email == email)
            .Select(message => PasskeyChangeLink.ToAdd(string.Empty, message))];

    /// <summary>The links to remove a passkey emailed to an address, oldest first — each relative to this service.</summary>
    protected async Task<IReadOnlyList<string>> QueuedPasskeyRemovalsAsync(string email) =>
        [.. (await OutboxEventsAsync<PasskeyRemovalRequestedEvent>())
            .Where(message => message.Email == email)
            .Select(message => PasskeyChangeLink.ToRemove(string.Empty, message))];

    /// <summary>Signs in with <paramref name="device"/>'s key from the sign-in page, as its script does.</summary>
    protected static async Task<HttpResponseMessage> SignInWithPasskeyAsync(
        HttpClient client, SoftwareAuthenticator device, Guid accountId, string origin = Origin)
    {
        var options = await SubmitFormAsync(client, "/login", "/login/passkey/request-options");
        options.StatusCode.Should().Be(HttpStatusCode.OK);
        var credential = device.Get(await options.Content.ReadAsStringAsync(), origin, accountId);
        return await SubmitFormAsync(client, "/login", "/login/passkey", ("credentialJson", credential));
    }

    /// <summary>Opens an emailed link to remove a passkey as a browser would, then presses its button.</summary>
    protected static Task<HttpResponseMessage> RemovePasskeyByLinkAsync(HttpClient client, string link)
    {
        var query = System.Web.HttpUtility.ParseQueryString(new Uri(new Uri(Origin), link).Query);
        return SubmitFormAsync(client, link, "/account/security/passkeys/remove", ("id", query["id"]), ("token", query["token"]));
    }

    /// <summary>
    /// The confirmation emails queued for an address, oldest first, as their outbox messages (no broker runs here,
    /// so they stay in the outbox). Each carries the link the email will hold, relative to this service.
    /// </summary>
    protected async Task<IReadOnlyList<QueuedLink>> QueuedConfirmationEmailsAsync(string email)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var bodies = await db.Set<OutboxMessage>()
            .Where(m => m.MessageType.Contains(nameof(EmailConfirmationRequestedEvent)))
            .OrderBy(m => m.SequenceNumber)
            .Select(m => m.Body)
            .ToListAsync();

        var options = PlatformJson.CreateDefault();
        return bodies
            .Select(body => JsonDocument.Parse(body).RootElement.GetProperty("message").Deserialize<EmailConfirmationRequestedEvent>(options)!)
            .Where(message => message.Email == email)
            .Select(message => new QueuedLink(message.UserId, ConfirmationLink.For(string.Empty, message), message.ReturnUrl))
            .ToList();
    }

    /// <summary>
    /// Signs in and runs the authorization request of a BFF client (PKCE); returns the authorize response — a
    /// redirect to the client carrying either the code or the error — and the PKCE verifier.
    /// </summary>
    protected async Task<(HttpResponseMessage Response, string Verifier)> AuthorizeAsync(
        HttpClient client, string email, BffClient bff, string password = Password)
    {
        await LoginAsync(client, email, password);

        var (path, verifier) = AuthorizationRequest(bff);
        var response = await client.GetAsync(path);
        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        return (response, verifier);
    }

    /// <summary>A BFF client's authorization request with a fresh PKCE challenge, and the verifier that redeems its code.</summary>
    protected static (string Path, string Verifier) AuthorizationRequest(BffClient bff)
    {
        var (verifier, challenge) = GeneratePkce();
        return (
            $"/connect/authorize?client_id={bff.ClientId}&redirect_uri={Uri.EscapeDataString(bff.RedirectUri)}&response_type=code&scope={Uri.EscapeDataString(bff.Scope)}&code_challenge={challenge}&code_challenge_method=S256",
            verifier);
    }

    /// <summary>Full Authorization Code + PKCE flow through the real endpoints (the player app unless
    /// <paramref name="bff"/> says otherwise); returns the token pair.</summary>
    protected async Task<TokenResponse> CompleteAuthorizationCodeFlowAsync(
        HttpClient client, string email, string password = Password, BffClient? bff = null)
    {
        await LoginAsync(client, email, password);
        return await TokensOfSignInAsync(client, bff);
    }

    /// <summary>
    /// The authorization request of a BFF client (the player app unless <paramref name="bff"/> says otherwise) on the sign-in
    /// <paramref name="client"/> already holds here, and its code redeemed; returns the tokens.
    /// </summary>
    protected static async Task<TokenResponse> TokensOfSignInAsync(HttpClient client, BffClient? bff = null)
    {
        bff ??= BffClient.User;
        var (path, verifier) = AuthorizationRequest(bff);
        var authorize = await client.GetAsync(path);
        authorize.StatusCode.Should().Be(HttpStatusCode.Redirect, await authorize.Content.ReadAsStringAsync());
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
    /// Registers + confirms a player and returns an access token: an admin signs in through the admin app, with a key
    /// (the player app never grants admin rights).
    /// </summary>
    protected async Task<string> RegisterConfirmAndGetTokenAsync(HttpClient client, string email, bool admin = false)
    {
        var userId = await RegisterAndConfirmAsync(client, email);
        if (!admin)
        {
            return (await CompleteAuthorizationCodeFlowAsync(client, email)).access_token;
        }

        await AssignAdminRoleAsync(userId);
        return (await AdminTokensAsync(client, email)).access_token;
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

    /// <summary>
    /// An account with no player and no role, unsaved — for a test that writes to the database itself and needs a row the
    /// database holds a player or a ban to (a player is its account's; a ban names the account that gave it).
    /// </summary>
    protected static IdentityUser<Guid> NewBareAccount(string prefix = "bare")
    {
        var email = UniqueEmail(prefix);
        var id = Guid.CreateVersion7();
        return new IdentityUser<Guid>
        {
            Id = id,
            UserName = id.ToString(),
            NormalizedUserName = id.ToString().ToUpperInvariant(),
            Email = email,
            NormalizedEmail = email.ToUpperInvariant(),
            SecurityStamp = Guid.NewGuid().ToString("N")
        };
    }

    /// <summary>Saves an account with no player and no role (<see cref="NewBareAccount"/>); returns its id.</summary>
    protected async Task<Guid> CreateBareAccountAsync(string prefix = "bare")
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var account = NewBareAccount(prefix);
        db.Users.Add(account);
        await db.SaveChangesAsync();
        return account.Id;
    }

    /// <summary>
    /// Fills the players' and the accounts' tables as a live platform would — <paramref name="count"/> confirmed players,
    /// each an account's, half of them with a display name — vacuumed and analyzed as autovacuum keeps them: with a
    /// handful of rows any index is cheapest, and a trigram index takes new rows into a pending list until a vacuum. The
    /// nicknames carry a tag of the call's own, so the rows are no other fixture's.
    /// </summary>
    protected static async Task SeedLiveVolumeAsync(IdentityDbContext db, string prefix, int count = 2000)
    {
        var tag = Guid.NewGuid().ToString("N")[..8];
        for (var i = 0; i < count; i++)
        {
            var account = NewBareAccount(prefix);
            db.Users.Add(account);
            var player = PlayerProfile.Create(account.Id, $"{prefix}-{tag}-{i:D5}", DateTime.UtcNow);
            if (i % 2 == 0)
            {
                player.SetDisplayName($"Seed Player {tag} {i}").IsSuccess.Should().BeTrue();
            }

            player.Activate();
            db.PlayerProfiles.Add(player);
        }

        await db.SaveChangesAsync();
        foreach (var entity in new[] { typeof(PlayerProfile), typeof(IdentityUser<Guid>) })
        {
            // A table name cannot be a parameter; it comes from the model, not from input.
            var analyze = "VACUUM ANALYZE " + db.Model.FindEntityType(entity)!.GetTableName();
            await db.Database.ExecuteSqlRawAsync(analyze);
        }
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

    private async Task LoginAsync(HttpClient client, string email, string password)
    {
        var loginResponse = await PostLoginAsync(client, email, password);
        loginResponse.StatusCode.Should().Be(HttpStatusCode.Redirect, await loginResponse.Content.ReadAsStringAsync());
    }

    /// <summary>Submits the sign-in page (with its anti-forgery token).</summary>
    protected static Task<HttpResponseMessage> PostLoginAsync(HttpClient client, string email, string password, string? returnUrl = null)
        => SubmitFormAsync(client, "/login", "/login", ("email", email), ("password", password), ("returnUrl", returnUrl));

    /// <summary>Submits the password page of the account <paramref name="client"/> is signed in here with.</summary>
    protected static Task<HttpResponseMessage> ChangePasswordAsync(HttpClient client, string currentPassword, string newPassword)
        => SubmitFormAsync(client, "/account/password", "/account/password",
            ("currentPassword", currentPassword), ("newPassword", newPassword));

    /// <summary>Submits the e-mail address page of the account <paramref name="client"/> is signed in here with.</summary>
    protected static Task<HttpResponseMessage> ChangeEmailAsync(HttpClient client, string newEmail, string currentPassword = Password)
        => SubmitFormAsync(client, "/account/email", "/account/email",
            ("newEmail", newEmail), ("currentPassword", currentPassword));

    /// <summary>
    /// The links to a new address queued for it, oldest first, as their outbox messages — each relative to this service.
    /// </summary>
    protected async Task<IReadOnlyList<string>> QueuedEmailChangesAsync(string newEmail) =>
        [.. (await OutboxEventsAsync<EmailChangeRequestedEvent>())
            .Where(message => message.Email == newEmail)
            .Select(message => EmailChangeLink.For(string.Empty, message))];

    /// <summary>
    /// Opens an emailed link to a new address as a browser would, then submits its page — the address and the token as the
    /// link carries them.
    /// </summary>
    protected static Task<HttpResponseMessage> ConfirmEmailChangeAsync(HttpClient client, string link)
    {
        var query = System.Web.HttpUtility.ParseQueryString(new Uri(new Uri("http://localhost"), link).Query);
        return SubmitFormAsync(client, link, "/account/email/confirm", ("email", query["email"]), ("token", query["token"]));
    }

    /// <summary>Submits the "forgot your password" page (with its anti-forgery token).</summary>
    protected static Task<HttpResponseMessage> ForgotPasswordAsync(HttpClient client, string email, string? returnUrl = null)
        => SubmitFormAsync(client, "/forgot-password", "/forgot-password", ("email", email), ("returnUrl", returnUrl));

    /// <summary>
    /// Opens an emailed reset link as a browser would, then submits its page with <paramref name="newPassword"/> — the
    /// account, the token and the return address as the link carries them.
    /// </summary>
    protected static Task<HttpResponseMessage> ResetPasswordAsync(HttpClient client, string link, string newPassword)
    {
        var query = System.Web.HttpUtility.ParseQueryString(new Uri(new Uri("http://localhost"), link).Query);
        return SubmitFormAsync(client, link, "/reset-password",
            ("userId", query["userId"]), ("token", query["token"]), ("returnUrl", query["returnUrl"]), ("newPassword", newPassword));
    }

    /// <summary>
    /// The password reset emails queued for an address, oldest first, as their outbox messages — each with the link it
    /// will hold, relative to this service.
    /// </summary>
    protected async Task<IReadOnlyList<QueuedLink>> QueuedPasswordResetsAsync(string email) =>
        [.. (await OutboxEventsAsync<PasswordResetRequestedEvent>())
            .Where(message => message.Email == email)
            .Select(message => new QueuedLink(message.UserId, ResetLink.For(string.Empty, message), message.ReturnUrl))];

    /// <summary>The events of a type as they wait in the outbox (no broker runs here).</summary>
    protected async Task<List<TEvent>> OutboxEventsAsync<TEvent>()
        where TEvent : IntegrationEvent
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var bodies = await db.Set<OutboxMessage>()
            .Where(m => m.MessageType.Contains(typeof(TEvent).Name))
            .OrderBy(m => m.SequenceNumber)
            .Select(m => m.Body)
            .ToListAsync();

        var options = PlatformJson.CreateDefault();
        return [.. bodies.Select(body => JsonDocument.Parse(body).RootElement.GetProperty("message").Deserialize<TEvent>(options)!)];
    }

    /// <summary>The markup of the page's input with the id <paramref name="id"/>.</summary>
    protected static string InputOf(string page, string id)
        => Regex.Match(page, $"<input id=\"{id}\"[^>]*>").Value;

    private static string ExtractAntiforgeryToken(string html)
    {
        const string marker = "name=\"__RequestVerificationToken\" value=\"";
        var start = html.IndexOf(marker, StringComparison.Ordinal);
        start.Should().BeGreaterThanOrEqualTo(0, "the form should carry an anti-forgery token");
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
        var scope = DecodeJwtPayload(accessToken).GetProperty("scope").GetString() ?? string.Empty;
        return scope.Split(' ', StringSplitOptions.RemoveEmptyEntries);
    }

    /// <summary>The claims of a JWT, read without checking its signature (the test asked this service for it).</summary>
    protected static JsonElement DecodeJwtPayload(string accessToken)
    {
        var payload = accessToken.Split('.')[1];
        payload = payload.Replace('-', '+').Replace('_', '/');
        payload += (payload.Length % 4) switch { 2 => "==", 3 => "=", _ => string.Empty };
        var json = Encoding.UTF8.GetString(Convert.FromBase64String(payload));
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.Clone();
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
    protected sealed record BffClient(string ClientId, string RedirectUri, string PostLogoutRedirectUri, string Scope)
    {
        public static readonly BffClient User = new(
            "user-bff", "http://localhost:5200/signin-oidc", "http://localhost:5200/signout-callback-oidc",
            "openid profile offline_access");

        public static readonly BffClient Admin = new(
            "admin-bff", "http://localhost:5300/signin-oidc", "http://localhost:5300/signout-callback-oidc",
            $"openid profile offline_access {PlatformAdminRequirement.RequiredScope}");
    }

    /// <summary>An email with a link waiting in the outbox: its account, its link and the return address it carries.</summary>
    protected sealed record QueuedLink(Guid UserId, string Link, string? ReturnUrl);

    protected sealed record TokenResponse(string access_token, string? refresh_token, string? id_token);

    /// <summary>A token endpoint error (RFC 6749 §5.2).</summary>
    protected sealed record TokenErrorResponse(string error, string? error_description);
}
