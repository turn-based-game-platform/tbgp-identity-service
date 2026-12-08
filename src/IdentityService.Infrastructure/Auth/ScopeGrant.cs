using Platform.Shared.Security;
using TurnBasedGame.IdentityService.Domain.Entities;

namespace TurnBasedGame.IdentityService.Infrastructure.Auth;

/// <summary>
/// Which scopes an account may be granted: granted = requested ∩ allowed for the client (OpenIddict refuses the rest
/// first, as <c>invalid_request</c>) ∩ allowed for the account and its sign-in method — this decides the last part. A
/// request holding a scope the account may not have is refused whole, never narrowed.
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
