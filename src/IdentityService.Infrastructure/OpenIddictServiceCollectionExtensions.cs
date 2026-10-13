using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OpenIddict.Abstractions;
using OpenIddict.Server;
using Platform.Shared.Kernel.Abstractions;
using Platform.Shared.Security;
using TurnBasedGame.IdentityService.Infrastructure.Auth;
using TurnBasedGame.IdentityService.Infrastructure.Data;

namespace TurnBasedGame.IdentityService.Infrastructure;

/// <summary>
/// OpenIddict server configuration: token endpoint, password + refresh grants, JWT
/// access tokens, and ban enforcement handlers. Also registers the platform user
/// context and admin policy (the Identity Service validates its own tokens locally via
/// OpenIddict, so it does not use the JwtBearer-based <c>AddPlatformSecurity</c>).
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
            })
            .AddServer(options =>
            {
                options.SetTokenEndpointUris("/connect/token");

                options.AllowPasswordFlow()
                    .AllowRefreshTokenFlow();

                options.AcceptAnonymousClients();

                options.AddDevelopmentEncryptionCertificate()
                    .AddDevelopmentSigningCertificate();

                options.UseAspNetCore()
                    .EnableTokenEndpointPassthrough();

                options.DisableAccessTokenEncryption();

                options.AddEventHandler<OpenIddictServerEvents.ProcessSignInContext>(builder =>
                    builder.UseScopedHandler<BanEnforcementHandler>());
                options.AddEventHandler<OpenIddictServerEvents.HandleTokenRequestContext>(builder =>
                    builder.UseScopedHandler<BanTokenRequestHandler>());
            })
            .AddValidation(options =>
            {
                options.UseLocalServer();
                options.UseAspNetCore();
            });

        // User context + admin policy (no JwtBearer — OpenIddict validates locally).
        services.AddHttpContextAccessor();
        services.AddSingleton<IUserContext, UserContext>();
        services.AddSingleton<ICurrentUserProvider>(sp => (UserContext)sp.GetRequiredService<IUserContext>());
        services.AddPlatformAuthorization();

        return services;
    }
}