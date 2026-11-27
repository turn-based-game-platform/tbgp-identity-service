using Microsoft.AspNetCore;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using OpenIddict.Server;

namespace TurnBasedGame.IdentityService.Infrastructure.Auth;

/// <summary>
/// Handles the end session endpoint (OpenID Connect RP-Initiated Logout): a BFF that signed its session out sends the
/// browser here, the account's sign-in cookie of this service is cleared — "sign in" in the same browser asks for the
/// password again — and OpenIddict sends the browser back to the client's post-logout address, which it checks against
/// the addresses the client registered.
/// </summary>
public sealed class EndSessionRequestHandler
    : IOpenIddictServerHandler<OpenIddictServerEvents.HandleEndSessionRequestContext>
{
    public async ValueTask HandleAsync(OpenIddictServerEvents.HandleEndSessionRequestContext context)
    {
        // As at the authorization endpoint, the server's middleware runs before the authentication middleware: the cookie
        // is cleared through the request's own context.
        if (context.Transaction.GetHttpRequest()?.HttpContext is { } httpContext)
        {
            await httpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
        }

        context.SignOut();
    }
}
