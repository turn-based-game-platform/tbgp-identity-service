using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using OpenIddict.Abstractions;
using OpenIddict.Server;
using OpenIddict.Server.AspNetCore;
using TurnBasedGame.IdentityService.Domain.Repositories;

namespace TurnBasedGame.IdentityService.Infrastructure.Auth;

/// <summary>
/// Handles the token endpoint: password grant (validates credentials, checks ban,
/// issues tokens) and refresh grant (checks ban before re-issuing). Maps the "Admin"
/// role to the <c>platform.admin</c> scope claim so downstream services can authorize
/// admin endpoints via the scope (spec §2.1, blueprint §12.3).
/// </summary>
public sealed class TokenRequestHandler(
    UserManager<IdentityUser<Guid>> userManager,
    IPlayerProfileRepository profiles,
    ILogger<TokenRequestHandler> logger)
    : IOpenIddictServerHandler<OpenIddictServerEvents.HandleTokenRequestContext>
{
    public async ValueTask HandleAsync(OpenIddictServerEvents.HandleTokenRequestContext context)
    {
        if (context.Request.IsPasswordGrantType())
        {
            await HandlePasswordAsync(context);
            return;
        }

        if (context.Request.IsRefreshTokenGrantType())
        {
            await HandleRefreshAsync(context);
        }
    }

    private async Task HandlePasswordAsync(OpenIddictServerEvents.HandleTokenRequestContext context)
    {
        var user = await userManager.FindByNameAsync(context.Request.Username!);
        if (user is null || !await userManager.CheckPasswordAsync(user, context.Request.Password!))
        {
            context.Reject(
                error: OpenIddictConstants.Errors.InvalidGrant,
                description: "Invalid email or password.");
            return;
        }

        if (await IsBannedAsync(user.Id))
        {
            context.Reject(
                error: OpenIddictConstants.Errors.AccessDenied,
                description: "This account has been banned.");
            return;
        }

        if (!user.EmailConfirmed)
        {
            context.Reject(
                error: OpenIddictConstants.Errors.InvalidGrant,
                description: "Email address is not confirmed.");
            return;
        }

        var principal = await CreatePrincipalAsync(user);
        context.SignIn(principal);
    }

    private async Task HandleRefreshAsync(OpenIddictServerEvents.HandleTokenRequestContext context)
    {
        var subject = context.Principal?.GetClaim(OpenIddictConstants.Claims.Subject);
        if (subject is not null && Guid.TryParse(subject, out var userId) && await IsBannedAsync(userId))
        {
            logger.LogWarning("Rejecting refresh token for banned user {UserId}", userId);
            context.Reject(
                error: OpenIddictConstants.Errors.AccessDenied,
                description: "This account has been banned.");
        }
    }

    private async Task<bool> IsBannedAsync(Guid userId)
    {
        var profile = await profiles.GetByUserIdAsync(userId);
        return profile is { IsBanned: true };
    }

    private async Task<ClaimsPrincipal> CreatePrincipalAsync(IdentityUser<Guid> user)
    {
        var identity = new ClaimsIdentity(
            authenticationType: OpenIddictServerAspNetCoreDefaults.AuthenticationScheme,
            nameType: OpenIddictConstants.Claims.Name,
            roleType: OpenIddictConstants.Claims.Role);

        identity.SetClaim(OpenIddictConstants.Claims.Subject, user.Id.ToString());
        identity.SetClaim(OpenIddictConstants.Claims.Name, user.UserName ?? user.Email ?? user.Id.ToString());
        identity.SetClaim(OpenIddictConstants.Claims.Email, user.Email ?? string.Empty);

        // Role → scope mapping: admins get the platform.admin scope.
        var roles = await userManager.GetRolesAsync(user);
        var scopes = new List<string> { "openid", "profile", "offline_access" };
        if (roles.Contains("Admin"))
        {
            scopes.Add("platform.admin");
        }

        identity.SetClaim("scope", string.Join(' ', scopes));

        identity.SetDestinations(static claim => claim.Type switch
        {
            OpenIddictConstants.Claims.Name or OpenIddictConstants.Claims.Email
                => [OpenIddictConstants.Destinations.AccessToken, OpenIddictConstants.Destinations.IdentityToken],
            _ => [OpenIddictConstants.Destinations.AccessToken]
        });

        var principal = new ClaimsPrincipal(identity);
        principal.SetAudiences("turn-based-game-platform");
        return principal;
    }
}