using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OpenIddict.Abstractions;
using OpenIddict.Server;
using OpenIddict.Server.AspNetCore;
using TurnBasedGame.IdentityService.Domain.Repositories;

namespace TurnBasedGame.IdentityService.Infrastructure.Auth;

/// <summary>
/// Rejects token issuance/refresh for banned players. Wired into the OpenIddict server
/// pipeline via <c>AddEventHandler</c>. A banned user can neither obtain a new access
/// token nor refresh an existing one (spec §2.1).
/// </summary>
public sealed class BanEnforcementHandler(
    IPlayerProfileRepository profiles,
    ILogger<BanEnforcementHandler> logger)
    : IOpenIddictServerHandler<OpenIddictServerEvents.ProcessSignInContext>
{
    public async ValueTask HandleAsync(OpenIddictServerEvents.ProcessSignInContext context)
    {
        var subject = context.Principal?.GetClaim(OpenIddictConstants.Claims.Subject);
        if (subject is null || !Guid.TryParse(subject, out var userId))
        {
            return;
        }

        var profile = await profiles.GetByUserIdAsync(userId);
        if (profile is { IsBanned: true })
        {
            logger.LogWarning("Rejecting token issuance for banned user {UserId}", userId);
            context.Reject(
                error: OpenIddictConstants.Errors.AccessDenied,
                description: "This account has been banned.");
        }
    }
}