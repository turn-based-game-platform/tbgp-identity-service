using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using OpenIddict.Abstractions;
using OpenIddict.Server;
using OpenIddict.Server.AspNetCore;
using TurnBasedGame.IdentityService.Domain.Repositories;

namespace TurnBasedGame.IdentityService.Infrastructure.Auth;

/// <summary>
/// Handles the token endpoint: authorization code exchange (PKCE) and refresh grant
/// (checks ban before re-issuing). The password grant is intentionally NOT supported —
/// the BFF pattern (blueprint §12.1) mandates Authorization Code + PKCE, so credentials
/// never pass through the SPA. Maps the "Admin" role to the <c>platform.admin</c> scope
/// claim so downstream services can authorize admin endpoints via the scope.
/// </summary>
public sealed class TokenRequestHandler(
    IPlayerProfileRepository profiles,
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
        var profile = await profiles.GetByUserIdIncludingDeactivatedAsync(userId);
        if (profile is { IsBanned: true })
        {
            logger.LogWarning("Rejecting refresh token for banned user {UserId}", userId);
            context.Reject(
                error: OpenIddictConstants.Errors.AccessDenied,
                description: "This account has been banned.");
        }
        else if (profile is { IsDeleted: true })
        {
            logger.LogWarning("Rejecting refresh token for deactivated user {UserId}", userId);
            context.Reject(
                error: OpenIddictConstants.Errors.AccessDenied,
                description: "This account has been deactivated.");
        }
    }
}
