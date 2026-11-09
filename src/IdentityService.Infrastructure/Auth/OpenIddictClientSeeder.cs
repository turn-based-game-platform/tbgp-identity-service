using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OpenIddict.Abstractions;
using Platform.Shared.Security;
using TurnBasedGame.IdentityService.Infrastructure.Logging;

namespace TurnBasedGame.IdentityService.Infrastructure.Auth;

/// <summary>
/// Seeds the BFF confidential clients (User BFF and Admin BFF) into OpenIddict. Each
/// BFF is a confidential client using Authorization Code + PKCE with a fixed redirect
/// URI; only the Admin BFF is permitted the admin scope (an admin signing in through the
/// User BFF never gets admin rights — least privilege per client). Idempotent — skips
/// clients that already exist. Invoked from Program.cs after migrations are applied (not
/// a hosted service, to avoid racing schema creation).
/// </summary>
public static class OpenIddictClientSeeder
{
    // The scopes every BFF client may request.
    private static readonly string[] ClientScopes =
    [
        OpenIddictConstants.Scopes.OpenId,
        OpenIddictConstants.Scopes.Profile,
        OpenIddictConstants.Scopes.OfflineAccess
    ];

    public static async Task SeedAsync(IServiceProvider services, ILogger logger, CancellationToken ct = default)
    {
        using var scope = services.CreateScope();
        var manager = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();
        var scopeManager = scope.ServiceProvider.GetRequiredService<IOpenIddictScopeManager>();

        await SeedScopesAsync(scopeManager, logger, ct);
        await SeedAsync(manager, "user-bff", "http://localhost:5200/signin-oidc", logger, ct);
        await SeedAsync(manager, "admin-bff", "http://localhost:5300/signin-oidc", logger, ct, adminScopes: true);
    }

    private static async Task SeedScopesAsync(IOpenIddictScopeManager scopeManager, ILogger logger, CancellationToken ct)
    {
        foreach (var scopeName in ClientScopes.Append(PlatformAdminRequirement.RequiredScope))
        {
            if (await scopeManager.FindByNameAsync(scopeName, ct) is not null)
            {
                continue;
            }

            await scopeManager.CreateAsync(new OpenIddictScopeDescriptor
            {
                Name = scopeName,
                DisplayName = scopeName
            }, ct);

            IdentityLog.ScopeSeeded(logger, scopeName);
        }
    }

    private static async Task SeedAsync(
        IOpenIddictApplicationManager manager,
        string clientId,
        string redirectUri,
        ILogger logger,
        CancellationToken ct,
        bool adminScopes = false)
    {
        if (await manager.FindByClientIdAsync(clientId, ct) is not null)
        {
            return;
        }

        var permissions = new List<string>
        {
            OpenIddictConstants.Permissions.Endpoints.Authorization,
            OpenIddictConstants.Permissions.Endpoints.Token,
            OpenIddictConstants.Permissions.Endpoints.Revocation,
            OpenIddictConstants.Permissions.GrantTypes.AuthorizationCode,
            OpenIddictConstants.Permissions.GrantTypes.RefreshToken,
            OpenIddictConstants.Permissions.ResponseTypes.Code
        };

        var scopes = adminScopes ? ClientScopes.Append(PlatformAdminRequirement.RequiredScope) : ClientScopes;
        permissions.AddRange(scopes.Select(scope => OpenIddictConstants.Permissions.Prefixes.Scope + scope));

        var descriptor = new OpenIddictApplicationDescriptor
        {
            ClientId = clientId,
            ClientSecret = "dev-secret-change-me",
            ClientType = OpenIddictConstants.ClientTypes.Confidential,
            ConsentType = OpenIddictConstants.ConsentTypes.Explicit,
            DisplayName = clientId,
            RedirectUris = { new Uri(redirectUri) },
            Requirements =
            {
                OpenIddictConstants.Requirements.Features.ProofKeyForCodeExchange
            }
        };

        foreach (var permission in permissions)
        {
            descriptor.Permissions.Add(permission);
        }

        await manager.CreateAsync(descriptor, ct);

        IdentityLog.ClientSeeded(logger, clientId);
    }
}
