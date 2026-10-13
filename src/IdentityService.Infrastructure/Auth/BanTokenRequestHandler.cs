using Microsoft.Extensions.Logging;
using OpenIddict.Abstractions;
using OpenIddict.Server;
using TurnBasedGame.IdentityService.Domain.Repositories;

namespace TurnBasedGame.IdentityService.Infrastructure.Auth;

/// <summary>
/// Rejects refresh-token requests for banned players. The password-grant and
/// authorization-code paths are guarded by <see cref="BanEnforcementHandler"/>
/// (ProcessSignInContext); this handler covers the refresh path, where the principal is
/// deserialized from the refresh token and no new sign-in occurs.
/// </summary>
public sealed class BanTokenRequestHandler(
    IPlayerProfileRepository profiles,
    ILogger<BanTokenRequestHandler> logger)
    : IOpenIddictServerHandler<OpenIddictServerEvents.HandleTokenRequestContext>
{
    public async ValueTask HandleAsync(OpenIddictServerEvents.HandleTokenRequestContext context)
    {
        var subject = context.Principal?.GetClaim(OpenIddictConstants.Claims.Subject);
        if (subject is null || !Guid.TryParse(subject, out var userId))
        {
            return;
        }

        var profile = await profiles.GetByUserIdAsync(userId);
        if (profile is { IsBanned: true })
        {
            logger.LogWarning("Rejecting token request for banned user {UserId}", userId);
            context.Reject(
                error: OpenIddictConstants.Errors.AccessDenied,
                description: "This account has been banned.");
        }
    }
}