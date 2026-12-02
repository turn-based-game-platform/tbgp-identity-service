using Microsoft.AspNetCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using OpenIddict.Abstractions;
using OpenIddict.Server;
using TurnBasedGame.IdentityService.Infrastructure.Logging;

namespace TurnBasedGame.IdentityService.Infrastructure.Auth;

/// <summary>
/// Runs at the token endpoint, where OpenIddict exchanges a code (PKCE) or a refresh token by itself, and stops a refresh
/// the account no longer warrants. A refresh re-checks what the sign-in checked: an account the gate refuses
/// (<see cref="SignInGate"/>), or one that no longer holds the role a granted scope needs, gets <c>invalid_grant</c> — the
/// standard answer for a grant that is no longer valid (RFC 6749 §5.2), on which a client ends its session and
/// the user signs in again, getting what the account holds now.
/// </summary>
public sealed class TokenRequestHandler(
    UserManager<IdentityUser<Guid>> userManager,
    SignInGate gate,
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

        var aborted = context.Transaction.GetHttpRequest()?.HttpContext.RequestAborted ?? CancellationToken.None;
        var user = await userManager.FindByIdAsync(userId.ToString());

        // A missing account holds no refresh token: only one never confirmed is deleted, and the gate never let it in.
        if (user is not null && await gate.RefusalAsync(user, aborted) is { } refusal)
        {
            context.Reject(error: OpenIddictConstants.Errors.InvalidGrant, description: refusal.Message);
            return;
        }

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
