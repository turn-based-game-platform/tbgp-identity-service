using System.Security.Cryptography;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using OpenIddict.Server;
using OpenIddict.Server.AspNetCore;
using OpenIddict.Validation.AspNetCore;
using Platform.Shared.Kernel.Abstractions;
using Platform.Shared.Security;
using TurnBasedGame.IdentityService.Application.Auth;
using TurnBasedGame.IdentityService.Infrastructure.Auth;
using TurnBasedGame.IdentityService.Infrastructure.Data;

namespace TurnBasedGame.IdentityService.Infrastructure;

/// <summary>
/// The OpenIddict server and validation: the code flow with PKCE and the refresh flow, JWT access tokens, the
/// authorization, token and end-session handlers, the tokens' keys and issuer; the authentication defaults, the user
/// context and the policies — the platform's, the owner's and <see cref="IdentityPolicies.SignedInHere"/> (no JwtBearer:
/// OpenIddict validates its own tokens).
/// </summary>
public static class OpenIddictServiceCollectionExtensions
{
    public static IServiceCollection AddIdentityOpenIddict(this IServiceCollection services)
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
                options.SetAuthorizationEndpointUris(AuthorizationRequests.Path);
                options.SetTokenEndpointUris("/connect/token");
                options.SetRevocationEndpointUris("/connect/revoke");
                options.SetEndSessionEndpointUris("/connect/endsession");

                options.AllowAuthorizationCodeFlow()
                    .RequireProofKeyForCodeExchange()
                    .AllowRefreshTokenFlow();

                options.UseAspNetCore();

                options.DisableAccessTokenEncryption();

                options.AddEventHandler<OpenIddictServerEvents.HandleAuthorizationRequestContext>(builder =>
                    builder.UseScopedHandler<AuthorizationRequestHandler>());
                options.AddEventHandler<OpenIddictServerEvents.HandleTokenRequestContext>(builder =>
                    builder.UseScopedHandler<TokenRequestHandler>());
                options.AddEventHandler<OpenIddictServerEvents.HandleEndSessionRequestContext>(builder =>
                    builder.UseScopedHandler<EndSessionRequestHandler>());
            })
            .AddValidation(options =>
            {
                options.UseLocalServer();
                options.UseAspNetCore();
            });

        // The authentication defaults, replacing those AddIdentity set (registered before): the cookie signs in and
        // out; the bearer token authenticates, challenges and forbids, so an API call gets 401/403, never a redirect. The
        // pages, the sign-in and /connect/authorize name the cookie scheme themselves.
        services.Configure<AuthenticationOptions>(options =>
        {
            options.DefaultScheme = IdentityConstants.ApplicationScheme;
            options.DefaultAuthenticateScheme = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme;
            options.DefaultSignInScheme = IdentityConstants.ApplicationScheme;
            options.DefaultSignOutScheme = IdentityConstants.ApplicationScheme;
            options.DefaultChallengeScheme = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme;
            options.DefaultForbidScheme = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme;
        });

        // A short access token: the services validate it on their own, so it stays good until it expires
        // (AuthOptions.AccessTokenLifetime).
        services.AddOptions<OpenIddictServerOptions>()
            .Configure<IOptions<AuthOptions>>((server, auth) => server.AccessTokenLifetime = auth.Value.AccessTokenLifetime);

        // The service's public address is the issuer of its tokens, whatever address a request came in by — a BFF in the
        // deployment's network and a browser at the edge see one issuer. Its scheme decides whether the endpoints take
        // only https requests: a local address over plain http (the local stack) lifts it. Behind an edge proxy that takes
        // TLS off, the proxy is trusted in ForwardedHeaders, so a request it forwarded counts as the browser's https.
        services.AddOptions<OpenIddictServerOptions>()
            .Configure<IOptions<AuthOptions>>((server, auth) => server.Issuer = new Uri(auth.Value.PublicAddress, UriKind.Absolute));
        // The keys of the tokens come from the settings, the same in every instance and across restarts: a new container
        // keeps reading the refresh tokens and codes it issued, and the services keep the key set they fetched.
        services.AddOptions<OpenIddictServerOptions>()
            .Configure<IOptions<AuthOptions>>((server, auth) =>
            {
                server.SigningCredentials.Add(new SigningCredentials(RsaKey(auth.Value.Keys.Signing), SecurityAlgorithms.RsaSha256));
                server.EncryptionCredentials.Add(new EncryptingCredentials(
                    RsaKey(auth.Value.Keys.Encryption), SecurityAlgorithms.RsaOAEP, SecurityAlgorithms.Aes256CbcHmacSha512));
            });
        services.AddOptions<OpenIddictServerAspNetCoreOptions>()
            .Configure<IOptions<AuthOptions>>((aspNetCore, auth) =>
                aspNetCore.DisableTransportSecurityRequirement = !auth.Value.IsPublicAddressHttps);

        services.AddHttpContextAccessor();
        services.AddSingleton<IUserContext, UserContext>();
        services.AddSingleton<ICurrentUserProvider>(sp => (UserContext)sp.GetRequiredService<IUserContext>());
        services.AddPlatformAuthorization();

        // The owner's actions: the admin scope and the owner role, read from the account store on every call. The pages
        // of one's own account: this service's sign-in cookie, whose challenge leads to the sign-in page.
        services.AddAuthorizationBuilder()
            .AddPolicy(IdentityPolicies.Owner, policy => policy.AddRequirements(new PlatformAdminRequirement(), new OwnerRequirement()))
            .AddPolicy(IdentityPolicies.SignedInHere, policy => policy
                .AddAuthenticationSchemes(IdentityConstants.ApplicationScheme)
                .RequireAuthenticatedUser());
        services.AddScoped<IAuthorizationHandler, OwnerAuthorizationHandler>();

        return services;
    }

    /// <summary>An RSA key from its PEM, named by its RFC 7638 thumbprint — a stable key id across restarts.</summary>
    private static RsaSecurityKey RsaKey(string pem)
    {
        var rsa = RSA.Create();
        rsa.ImportFromPem(pem);
        var key = new RsaSecurityKey(rsa);
        key.KeyId = Base64UrlEncoder.Encode(key.ComputeJwkThumbprint());
        return key;
    }
}
