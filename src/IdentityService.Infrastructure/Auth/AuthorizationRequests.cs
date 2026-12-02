using Microsoft.AspNetCore.WebUtilities;
using OpenIddict.Abstractions;

namespace TurnBasedGame.IdentityService.Infrastructure.Auth;

/// <summary>
/// An app's authorization request as the sign-in page receives it — the local return address the cookie's challenge
/// leads to — read for what the page should offer, as an identity provider's sign-in page reads its pending request. What
/// it reads decides nothing: the authorization endpoint checks the sign-in it gets.
/// </summary>
public static class AuthorizationRequests
{
    /// <summary>The authorization endpoint's path.</summary>
    public const string Path = "/connect/authorize";

    /// <summary>Whether <paramref name="returnUrl"/> is an authorization request whose scopes take a sign-in with a passkey.</summary>
    public static bool AsksForAPasskey(string? returnUrl)
    {
        var query = returnUrl?.IndexOf('?', StringComparison.Ordinal) ?? -1;
        if (query < 0 || !returnUrl![..query].Equals(Path, StringComparison.Ordinal))
        {
            return false;
        }

        var scopes = QueryHelpers.ParseQuery(returnUrl[query..])[OpenIddictConstants.Parameters.Scope].ToString();
        return ScopeGrant.AsksForAPasskey(scopes.Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }
}
