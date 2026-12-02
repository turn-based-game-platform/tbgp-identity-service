using Microsoft.AspNetCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using OpenIddict.Abstractions;
using OpenIddict.Server;
using TurnBasedGame.IdentityService.Domain.Repositories;
using TurnBasedGame.IdentityService.Infrastructure.Logging;

namespace TurnBasedGame.IdentityService.Infrastructure.Auth;

/// <summary>
/// Handles the token endpoint: authorization code exchange (PKCE) and the refresh grant. The password grant is
/// intentionally NOT supported — the BFF pattern mandates Authorization Code + PKCE, so
/// credentials never pass through the SPA. A refresh re-checks what the sign-in checked: a banned or deactivated
/// account, or one that no longer holds the role a granted scope needs, gets <c>invalid_grant</c> — the
/// standard answer for a grant that is no longer valid (RFC 6749 §5.2), on which a client ends its session and
/// the user signs in again, getting what the account holds now.
/// </summary>
public sealed class TokenRequestHandler(
    IPlayerProfileRepository profiles,
    UserManager<IdentityUser<Guid>> userManager,
    ILogger<TokenRequestHandler> logger)
    : IOpenIddictServerHandler<OpenIddictServerEvents.HandleTokenRequestContext>
{
    public async ValueTask HandleAsync(OpenIddictServerEvents.HandleTokenRequestContext context)
    {
        if (context.Request.IsRefreshTokenGrantType())
        {
            await HandleRefreshAsync(context);
        }
    }

    private async Task HandleRefreshAsync(OpenIddictServerEvents.HandleTokenRequestContext context)
    {
        var subject = context.Principal?.GetClaim(OpenIddictConstants.Claims.Subject);
        if (subject is null || !Guid.TryParse(subject, out var userId))
        {
            return;
        }

        // Include deactivated profiles (hidden by the query filter) so refresh is rejected too.
        var aborted = context.Transaction.GetHttpRequest()?.HttpContext.RequestAborted ?? CancellationToken.None;
        var profile = await profiles.GetForSignInAsync(userId, aborted);
        if (profile is { IsBanned: true })
        {
            IdentityLog.RefreshRejectedBanned(logger, userId);
            context.Reject(
                error: OpenIddictConstants.Errors.InvalidGrant,
                description: "This account has been banned.");
            return;
        }

        if (profile is { IsDeleted: true })
        {
            IdentityLog.RefreshRejectedDeactivated(logger, userId);
            context.Reject(
                error: OpenIddictConstants.Errors.InvalidGrant,
                description: "This account has been deactivated.");
            return;
        }

        var user = await userManager.FindByIdAsync(userId.ToString());
        IList<string> roles = user is null ? [] : await userManager.GetRolesAsync(user);
        // The refresh token keeps the whole principal of the sign-in, its method too.
        var notAllowed = ScopeGrant.NotAllowed(context.Principal!.GetScopes(), roles, SignInClaims.MethodOf(context.Principal!));
        if (notAllowed.Count > 0)
        {
            IdentityLog.RefreshRejectedScopes(logger, userId, string.Join(' ', notAllowed));
            context.Reject(
                error: OpenIddictConstants.Errors.InvalidGrant,
                description: "This account no longer holds the access this session was granted.");
        }
    }
}
