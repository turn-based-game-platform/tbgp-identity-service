using Platform.Shared.Security;
using TurnBasedGame.IdentityService.Domain.Entities;

namespace TurnBasedGame.IdentityService.Infrastructure.Auth;

/// <summary>
/// Which scopes an account may be granted: granted = requested ∩ allowed for the client ∩ allowed for the account. A
/// scope is the client's delegation — what the app asks to do for the player — and the account part decides whether
/// the player may delegate it. OpenIddict enforces the client part before any handler runs (a scope the client is not
/// permitted is refused as an <c>invalid_request</c>); this decides the account part — a scope that needs rights the
/// account lacks. Such a request is refused outright rather than answered with fewer scopes: a client that asks for
/// admin access is the admin app, and "signed in, then 403 everywhere" helps nobody.
/// </summary>
public static class ScopeGrant
{
    // The scopes only an account with the rights may hold; every other scope is open to every account.
    private static readonly IReadOnlyDictionary<string, Func<AccountRole, bool>> Entitled = new Dictionary<string, Func<AccountRole, bool>>
    {
        [PlatformAdminRequirement.RequiredScope] = role => role.HoldsAdminRights()
    };

    /// <summary>The scopes the account may not hold with these roles; empty when all of them are allowed.</summary>
    public static IReadOnlyList<string> NotAllowed(IEnumerable<string> scopes, IEnumerable<string> roles)
    {
        var role = AccountRoles.RoleOf(roles);
        return scopes
            .Where(scope => Entitled.TryGetValue(scope, out var entitled) && !entitled(role))
            .ToList();
    }
}
