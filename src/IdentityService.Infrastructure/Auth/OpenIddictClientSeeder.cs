using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OpenIddict.Abstractions;
using Platform.Shared.Infrastructure.Persistence;
using Platform.Shared.Security;
using TurnBasedGame.IdentityService.Infrastructure.Data;
using TurnBasedGame.IdentityService.Infrastructure.Logging;

namespace TurnBasedGame.IdentityService.Infrastructure.Auth;

/// <summary>
/// Seeds the BFF confidential clients (User BFF and Admin BFF) into OpenIddict and brings them up to their settings
/// (<see cref="ClientsOptions"/>) at every start: a client that exists gets the redirect URI and the secret of the
/// settings, so changing either is a change of the environment file and a restart. Each BFF is a confidential client
/// using Authorization Code + PKCE; only the Admin BFF is permitted the admin scope (an admin signing in through the User
/// BFF never gets admin rights — least privilege per client): the server refuses a scope its client is not permitted
/// before any handler of this service runs. Invoked from Program.cs after migrations are applied (not a
/// hosted service, to avoid racing schema creation), in one transaction under a lock of its own, so instances starting
/// together seed one at a time.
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

    /// <summary>The key of the seed's transaction lock.</summary>
    private const string SeedLock = "identity:seed:clients";

    public static async Task SeedAsync(IServiceProvider services, ILogger logger, CancellationToken ct = default)
    {
        using var scope = services.CreateScope();
        var manager = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();
        var scopeManager = scope.ServiceProvider.GetRequiredService<IOpenIddictScopeManager>();
        var clients = scope.ServiceProvider.GetRequiredService<IOptions<ClientsOptions>>().Value;

        // Instances starting together seed one at a time: the next waits for this one to commit, then finds the clients
        // and the scopes there. OpenIddict's stores save through this scope's context, inside the transaction.
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.Database.LockForTransactionAsync(SeedLock, ct);

        await SeedScopesAsync(scopeManager, logger, ct);
        await SeedAsync(manager, UserBffClientId, clients.UserBff, logger, ct);
        await SeedAsync(manager, AdminBffClientId, clients.AdminBff, logger, ct, adminScopes: true);
        await transaction.CommitAsync(ct);
    }

    /// <summary>The player app's BFF.</summary>
    public const string UserBffClientId = "user-bff";

    /// <summary>The admin app's BFF.</summary>
    public const string AdminBffClientId = "admin-bff";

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
        ClientSettings settings,
        ILogger logger,
        CancellationToken ct,
        bool adminScopes = false)
    {
        var permissions = new List<string>
        {
            OpenIddictConstants.Permissions.Endpoints.Authorization,
            OpenIddictConstants.Permissions.Endpoints.Token,
            OpenIddictConstants.Permissions.Endpoints.Revocation,
            OpenIddictConstants.Permissions.Endpoints.EndSession,
            OpenIddictConstants.Permissions.GrantTypes.AuthorizationCode,
            OpenIddictConstants.Permissions.GrantTypes.RefreshToken,
            OpenIddictConstants.Permissions.ResponseTypes.Code
        };

        var scopes = adminScopes ? ClientScopes.Append(PlatformAdminRequirement.RequiredScope) : ClientScopes;
        permissions.AddRange(scopes.Select(scope => OpenIddictConstants.Permissions.Prefixes.Scope + scope));

        var descriptor = new OpenIddictApplicationDescriptor
        {
            ClientId = clientId,
            ClientSecret = settings.ClientSecret,
            ClientType = OpenIddictConstants.ClientTypes.Confidential,

            // The platform's own apps: no page asks the player's consent to them, so it is implied.
            ConsentType = OpenIddictConstants.ConsentTypes.Implicit,
            DisplayName = clientId,
            RedirectUris = { new Uri(settings.RedirectUri, UriKind.Absolute) },
            PostLogoutRedirectUris = { new Uri(settings.PostLogoutRedirectUri, UriKind.Absolute) },
            Requirements =
            {
                OpenIddictConstants.Requirements.Features.ProofKeyForCodeExchange
            }
        };

        foreach (var permission in permissions)
        {
            descriptor.Permissions.Add(permission);
        }

        // The secret is given in the clear: OpenIddict hashes it, and on an update stores it again when it differs from
        // the stored one — which it always does, being stored hashed.
        var existing = await manager.FindByClientIdAsync(clientId, ct);
        if (existing is null)
        {
            await manager.CreateAsync(descriptor, ct);
            IdentityLog.ClientSeeded(logger, clientId);
            return;
        }

        await manager.UpdateAsync(existing, descriptor, ct);
        IdentityLog.ClientUpdated(logger, clientId);
    }
}
