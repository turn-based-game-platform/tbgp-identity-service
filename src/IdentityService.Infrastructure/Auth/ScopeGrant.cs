using Platform.Shared.Security;
using TurnBasedGame.IdentityService.Domain.Entities;

namespace TurnBasedGame.IdentityService.Infrastructure.Auth;

/// <summary>
/// Which scopes an account may be granted: granted = requested ∩ allowed for the client ∩ allowed for the account. A
/// scope is the client's delegation — what the app asks to do for the player — and the account part decides whether
/// the player may delegate it. OpenIddict enforces the client part before any handler runs (a scope the client is not
/// permitted is refused as an <c>invalid_request</c>); this decides the account part — a scope that needs rights the
/// account lacks, or a sign-in it was not made with. Such a request is refused outright rather than answered with fewer
/// scopes: a client that asks for admin access is the admin app, and "signed in, then 403 everywhere" helps nobody.
/// </summary>
public static class ScopeGrant
{
    // The scopes only an account with admin rights may hold, and only in a sign-in made with a passkey: a password, or a
    // mailbox that resets it, opens no admin app.
    private static readonly HashSet<string> AdminScopes = [PlatformAdminRequirement.RequiredScope];

    /// <summary>
    /// The scopes the account may not hold with these roles in a sign-in made by <paramref name="signInMethod"/>
    /// (<see cref="SignInClaims"/>); empty when all of them are allowed.
    /// </summary>
    public static IReadOnlyList<string> NotAllowed(IEnumerable<string> scopes, IEnumerable<string> roles, string? signInMethod)
    {
        var entitled = AccountRoles.RoleOf(roles).HoldsAdminRights() && signInMethod == SignInClaims.Passkey;
        return [.. scopes.Where(scope => AdminScopes.Contains(scope) && !entitled)];
    }

    /// <summary>Whether a request for these scopes takes a sign-in with a passkey.</summary>
    public static bool AsksForAPasskey(IEnumerable<string> scopes) => scopes.Any(AdminScopes.Contains);
}
