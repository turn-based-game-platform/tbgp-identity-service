using Platform.Shared.Security;

namespace TurnBasedGame.IdentityService.Infrastructure.Auth;

/// <summary>
/// Which scopes an account may be granted: granted = requested ∩ allowed for the client ∩ allowed for the
/// account. OpenIddict enforces the client part before any handler runs (a scope the client is not permitted is
/// refused with <c>invalid_scope</c>); this decides the account part — a scope that needs a role the account
/// lacks. Such a request is refused outright rather than answered with fewer scopes: a client that asks for
/// admin access is the admin app, and "signed in, then 403 everywhere" helps nobody.
/// </summary>
public static class ScopeGrant
{
    // The scopes only an account with the role may hold; every other scope is open to every account.
    private static readonly IReadOnlyDictionary<string, string> RequiredRoles = new Dictionary<string, string>
    {
        [PlatformAdminRequirement.RequiredScope] = AccountRoles.Admin
    };

    /// <summary>The scopes the account may not hold with these roles; empty when all of them are allowed.</summary>
    public static IReadOnlyList<string> NotAllowed(IEnumerable<string> scopes, IEnumerable<string> roles)
    {
        var held = roles.ToHashSet(StringComparer.Ordinal);
        return scopes
            .Where(scope => RequiredRoles.TryGetValue(scope, out var role) && !held.Contains(role))
            .ToList();
    }
}
