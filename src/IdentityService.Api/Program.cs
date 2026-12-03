using FluentValidation;
using Microsoft.Extensions.Options;
using Microsoft.OpenApi;
using Platform.Shared.Caching;
using Platform.Shared.Infrastructure;
using Platform.Shared.Infrastructure.Persistence;
using Platform.Shared.Web;
using Serilog;
using TurnBasedGame.IdentityService.Api.Endpoints;
using TurnBasedGame.IdentityService.Api.Operator;
using TurnBasedGame.IdentityService.Api.Pages;
using TurnBasedGame.IdentityService.Application.Commands.Register;
using TurnBasedGame.IdentityService.Infrastructure;
using TurnBasedGame.IdentityService.Infrastructure.Auth;
using TurnBasedGame.IdentityService.Infrastructure.Data;

// A container's health check runs this program with --healthcheck: it asks the running process's /ready and exits
// before anything below starts.
if (await ReadinessProbe.RunIfAskedAsync(args) is { } exitCode)
{
    return exitCode;
}

LoggingExtensions.ConfigurePlatformBootstrapLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);

    // First: the deployment's environment (addresses, connection strings, secrets) is the last configuration layer,
    // and every registration below reads its settings when it is added.
    builder.UsePlatformEnvironmentFile();

    builder.UsePlatformSerilog();

    // The API document, described from this process's own comments; the sign-in, the registration and an account's own
    // pages are forms of this service, outside it.
    builder.Services.AddOpenApi(options => options.UsePlatformDocument(
        "Identity service",
        "The platform's players and accounts: a player's names and avatar, the picker that finds players, closing one's own " +
        "account; the admins' registry of the accounts and their moderation, the owner's admins and the email templates the " +
        "platform sends in its own name.",
        new Dictionary<string, string>
        {
            [IdentityEndpoints.PlayersTag] = "The players — the people in the games: their profiles, names and avatars.",
            [IdentityEndpoints.AccountsTag] = "The accounts — the sign-in and its life: closing one's own; an admin's registry, " +
                "ban and closing; the owner's admins.",
            [EmailTemplateEndpoints.Tag] = "The email provider's templates the platform's emails are made of — the owner's."
        }));

    // A caller of the API proves itself with an access token this service issues, which OpenIddict's validation reads —
    // not ASP.NET Core's Bearer scheme, by which the platform's document finds a token by itself — so the document is told.
    builder.Services.AddSingleton(new PlatformApiSecurity("Bearer", new OpenApiSecurityScheme
    {
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        Description = "An access token this service issues, in the Authorization header."
    }));

    builder.Services.AddIdentityInfrastructure(builder.Configuration);
    builder.Services.AddIdentityMessaging(builder.Configuration);
    builder.Services.AddIdentityOpenIddict();

    // Where the sign-in here asks a browser without it to sign in: the sign-in page, which returns it where it was.
    builder.Services.ConfigureApplicationCookie(cookie =>
    {
        cookie.LoginPath = PageLinks.Login;
        cookie.ReturnUrlParameter = PageLinks.ReturnUrlParameter;
    });

    // Shared Redis for read-through profile caching (IPlatformCache) + the eviction collector. Redis is only a
    // cache here: while it is down the reads go to the database and /ready reports it degraded.
    builder.Services.AddPlatformRedisCache(builder.Configuration);

    builder.Services.AddMediatR(cfg => cfg.RegisterServicesFromAssembly(typeof(RegisterCommand).Assembly));
    builder.Services.AddValidatorsFromAssembly(typeof(RegisterCommand).Assembly);
    // The platform pipeline: Logging → Validation (the validators above) → CacheInvalidation → SaveChanges.
    builder.Services.AddPlatformBehaviors();

    // The one platform JSON policy for every channel here — HTTP, the bus and the Redis cache.
    builder.Services.AddPlatformJson();
    builder.Services.AddPlatformWeb();
    builder.Services.AddAntiforgery();
    // The account pages are Razor components rendered by the endpoints, under the brand of the deployment's environment.
    builder.Services.AddRazorComponents();
    builder.Services.AddOptions<BrandingOptions>()
        .Bind(builder.Configuration.GetSection(BrandingOptions.SectionName))
        .Validate(o => !string.IsNullOrWhiteSpace(o.Name), $"{BrandingOptions.SectionName}:{nameof(BrandingOptions.Name)} is required.")
        .ValidateOnStart();
    builder.Services.AddAttemptLimits();

    var app = builder.Build();

    // The operator's recovery of an account (--recover-account): the service's own code against its database, on the
    // server; the web host never starts.
    if (RecoverAccountCommandLine.IsAsked(args))
    {
        return await RecoverAccountCommandLine.RunAsync(args, app.Services, Console.In, Console.Out);
    }

    app.UsePlatformRequestLogging();

    // The error middleware first, so a failure anywhere below (authentication, antiforgery, an endpoint)
    // and every bodyless error status answer with the platform problem body.
    app.UsePlatformWeb();

    // Refuse an attempt over its limit before any work on it (authentication, anti-forgery, the endpoint).
    app.UseRateLimiter();

    // The API document and the page that reads it, where the deployment publishes them (Diagnostics:ApiDocument).
    app.MapPlatformOpenApi();

    // The account pages' script (wwwroot): before authentication, since the pages that load it are open to anyone.
    app.UseStaticFiles();

    app.UseAuthentication();
    app.UseAuthorization();
    app.UseAntiforgery();

    app.MapAuthEndpoints();
    app.MapRegistrationEndpoints();
    app.MapPasswordResetEndpoints();
    app.MapAccountEndpoints();
    app.MapSecurityEndpoints();
    app.MapIdentityEndpoints();
    app.MapEmailTemplateEndpoints();
    app.MapPlatformVersion("identity-service");

    // Apply EF Core migrations under a PostgreSQL advisory lock, so instances starting together never migrate at once.
    app.ApplyMigrations<IdentityDbContext>();

    // Seed BFF confidential clients after the schema exists.
    await OpenIddictClientSeeder.SeedAsync(app.Services, app.Logger);

    // The roles, and the owner while the platform has none. A deployment — whatever its environment's name, the one that
    // mounts its environment file — does not start without its owner; the local stack and the tests seed one when named.
    await OwnerSeeder.SeedAsync(
        app.Services,
        app.Services.GetRequiredService<IOptions<OwnerOptions>>().Value,
        ownerRequired: File.Exists(EnvironmentFileExtensions.DefaultPath),
        app.Logger);

    app.Run();
}
catch (Exception ex)
{
    Log.Fatal(ex, "Application terminated unexpectedly");
    throw;
}
finally
{
    Log.CloseAndFlush();
}

return 0;

/// <summary>
/// Exposed for integration tests (WebApplicationFactory).
/// </summary>
public partial class Program { }
