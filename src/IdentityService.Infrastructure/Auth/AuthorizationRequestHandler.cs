using System.Security.Claims;
using Microsoft.AspNetCore;
using Microsoft.AspNetCore.Identity;
using OpenIddict.Abstractions;
using OpenIddict.Server;
using OpenIddict.Server.AspNetCore;
using TurnBasedGame.IdentityService.Domain.Repositories;

namespace TurnBasedGame.IdentityService.Infrastructure.Auth;

/// <summary>
/// Handles the authorization endpoint (Authorization Code flow + PKCE). The user is
/// already authenticated via the Identity Service's own cookie (login session). This
/// handler enforces the login gate (ban + email confirmation) and signs in the
/// authorization code principal. The code is later exchanged at the token endpoint.
/// </summary>
public sealed class AuthorizationRequestHandler(
    UserManager<IdentityUser<Guid>> userManager,
    IPlayerProfileRepository profiles)
    : IOpenIddictServerHandler<OpenIddictServerEvents.HandleAuthorizationRequestContext>
{
    public async ValueTask HandleAsync(OpenIddictServerEvents.HandleAuthorizationRequestContext context)
    {
        // The user must be authenticated via the Identity Service's login cookie.
        var httpContext = context.Transaction.GetHttpRequest()?.HttpContext;
        var user = httpContext is null ? null : await userManager.GetUserAsync(httpContext.User);
        if (user is null)
        {
            context.Reject(
                error: OpenIddictConstants.Errors.LoginRequired,
                description: "The user is not logged in.");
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
                error: OpenIddictConstants.Errors.AccessDenied,
                description: "Email address is not confirmed.");
            return;
        }

        var principal = await CreatePrincipalAsync(user);
        context.SignIn(principal);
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