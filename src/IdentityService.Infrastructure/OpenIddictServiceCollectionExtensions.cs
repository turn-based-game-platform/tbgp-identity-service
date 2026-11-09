using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OpenIddict.Abstractions;
using OpenIddict.Server;
using OpenIddict.Validation.AspNetCore;
using Platform.Shared.Kernel.Abstractions;
using Platform.Shared.Security;
using TurnBasedGame.IdentityService.Application.Auth;
using TurnBasedGame.IdentityService.Infrastructure.Auth;
using TurnBasedGame.IdentityService.Infrastructure.Data;

namespace TurnBasedGame.IdentityService.Infrastructure;

/// <summary>
/// OpenIddict server configuration: authorization code flow with PKCE (mandatory for
/// SPA/BFF clients), refresh token flow, JWT access tokens, and ban enforcement
/// handlers. Also registers the platform user context and admin policy (the Identity
/// Service validates its own tokens locally via OpenIddict, so it does not use the
/// JwtBearer-based <c>AddPlatformSecurity</c>).
/// </summary>
public static class OpenIddictServiceCollectionExtensions
{
    public static IServiceCollection AddIdentityOpenIddict(
        this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOpenIddict()
            .AddCore(options =>
            {
                options.UseEntityFrameworkCore()
                    .UseDbContext<IdentityDbContext>()
                    .ReplaceDefaultEntities<Guid>();

                // OpenIddict writes an entry for every token and authorization it issues and never deletes one itself:
                // its Quartz job removes those expired, revoked or redeemed and older than 14 days, every hour, on the
                // platform scheduler (one instance of the service runs it).
                options.UseQuartz();
            })
            .AddServer(options =>
            {
                options.SetAuthorizationEndpointUris("/connect/authorize");
                options.SetTokenEndpointUris("/connect/token");
                options.SetRevocationEndpointUris("/connect/revoke");

                options.AllowAuthorizationCodeFlow()
                    .RequireProofKeyForCodeExchange()
                    .AllowRefreshTokenFlow();

                options.AddDevelopmentEncryptionCertificate()
                    .AddDevelopmentSigningCertificate();

                options.UseAspNetCore()
                    .DisableTransportSecurityRequirement(); // allow HTTP in dev/tests; HTTPS enforced in prod

                options.DisableAccessTokenEncryption();

                options.AddEventHandler<OpenIddictServerEvents.HandleAuthorizationRequestContext>(builder =>
                    builder.UseScopedHandler<AuthorizationRequestHandler>());
                options.AddEventHandler<OpenIddictServerEvents.HandleTokenRequestContext>(builder =>
                    builder.UseScopedHandler<TokenRequestHandler>());
            })
            .AddValidation(options =>
            {
                options.UseLocalServer();
                options.UseAspNetCore();
            });

        // The Identity cookie (registered by AddIdentity) is the default scheme for the
        // login session. OpenIddict's UseAspNetCore() would otherwise override the
        // default scheme, breaking SignInAsync on the login endpoint. Set ALL defaults
        // explicitly — DefaultAuthenticateScheme is what UseAuthentication() reads, and
        // it does NOT fall back to DefaultScheme when explicitly set by OpenIddict.
        //
        // DefaultAuthenticateScheme must be the OpenIddict validation (JWT) scheme so
        // that API endpoints (RequireAuthorization) authenticate Bearer tokens. The
        // login endpoints use the cookie scheme explicitly via SignInAsync, so they do
        // not depend on the default authenticate scheme.
        services.Configure<AuthenticationOptions>(options =>
        {
            options.DefaultScheme = IdentityConstants.ApplicationScheme;
            options.DefaultAuthenticateScheme = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme;
            options.DefaultSignInScheme = IdentityConstants.ApplicationScheme;
            options.DefaultSignOutScheme = IdentityConstants.ApplicationScheme;
            // API endpoints are called by the BFF with a Bearer token, so challenge/forbid
            // must return 401/403 (ProblemDetails), NOT redirect to the cookie login page.
            // /login and /connect/authorize use the cookie scheme explicitly, so they are
            // unaffected by these defaults.
            options.DefaultChallengeScheme = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme;
            options.DefaultForbidScheme = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme;
        });

        // A short access token: the services validate it on their own, so a ban or a taken role reaches a signed-in
        // player only when the token is renewed (AuthOptions.AccessTokenLifetime, blueprint §12.2).
        services.AddOptions<OpenIddictServerOptions>()
            .Configure<IOptions<AuthOptions>>((server, auth) => server.AccessTokenLifetime = auth.Value.AccessTokenLifetime);

        // User context + admin policy (no JwtBearer — OpenIddict validates locally).
        services.AddHttpContextAccessor();
        services.AddSingleton<IUserContext, UserContext>();
        services.AddSingleton<ICurrentUserProvider>(sp => (UserContext)sp.GetRequiredService<IUserContext>());
        services.AddPlatformAuthorization();

        // The owner's actions: the admin scope and the owner role, read from the account store on every call.
        services.AddAuthorizationBuilder()
            .AddPolicy(IdentityPolicies.Owner, policy => policy.AddRequirements(new PlatformAdminRequirement(), new OwnerRequirement()));
        services.AddScoped<IAuthorizationHandler, OwnerAuthorizationHandler>();

        return services;
    }
}
