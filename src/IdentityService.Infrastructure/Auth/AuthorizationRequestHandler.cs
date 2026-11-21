using System.Security.Claims;
using MediatR;
using Microsoft.AspNetCore;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using OpenIddict.Abstractions;
using OpenIddict.Server;
using OpenIddict.Server.AspNetCore;
using TurnBasedGame.IdentityService.Application.Commands.SyncAdminBadge;
using TurnBasedGame.IdentityService.Domain.Entities;
using TurnBasedGame.IdentityService.Domain.Repositories;

namespace TurnBasedGame.IdentityService.Infrastructure.Auth;

/// <summary>
/// Handles the authorization endpoint (Authorization Code flow + PKCE). The user is
/// already authenticated via the Identity Service's own cookie (login session). This
/// handler enforces the login gate (ban, deactivation, email confirmation), brings the
/// admin badge up to date, decides the granted scopes (<see cref="ScopeGrant"/>) and signs
/// in the authorization code principal. The code is later exchanged at the token endpoint.
/// </summary>
public sealed class AuthorizationRequestHandler(
    UserManager<IdentityUser<Guid>> userManager,
    IPlayerProfileRepository profiles,
    ISender sender)
    : IOpenIddictServerHandler<OpenIddictServerEvents.HandleAuthorizationRequestContext>
{
    public async ValueTask HandleAsync(OpenIddictServerEvents.HandleAuthorizationRequestContext context)
    {
        // The OpenIddict server middleware runs at the very start of the pipeline (via
        // IStartupFilter), BEFORE UseAuthentication(). HttpContext.User is therefore not
        // yet populated by the cookie handler, so we must authenticate explicitly.
        var httpContext = context.Transaction.GetHttpRequest()?.HttpContext;
        if (httpContext is null)
        {
            context.Reject(
                error: OpenIddictConstants.Errors.LoginRequired,
                description: "The user is not logged in.");
            return;
        }

        var authResult = await httpContext.AuthenticateAsync(IdentityConstants.ApplicationScheme);
        var user = authResult?.Principal is null ? null : await userManager.GetUserAsync(authResult.Principal);
        if (user is null)
        {
            // Not authenticated: redirect to the login page, preserving the original
            // authorize request so the user returns here after signing in. Rejecting
            // with LoginRequired would instead bounce straight back to the client's
            // redirect_uri with an error, which is not the interactive login flow.
            // The return address is a local path: the pages follow nothing else (no open redirect).
            var request = httpContext.Request;
            var returnUrl = $"{request.PathBase}{request.Path}{request.QueryString}";
            var loginUrl = $"{request.Scheme}://{request.Host}{request.PathBase}/login?returnUrl={Uri.EscapeDataString(returnUrl)}";
            httpContext.Response.Redirect(loginUrl);
            context.HandleRequest();
            return;
        }

        // Include deactivated profiles (hidden by the query filter) so the gate can reject them.
        var profile = await profiles.GetByUserIdIncludingDeactivatedAsync(user.Id);
        if (profile is { IsBanned: true })
        {
            context.Reject(
                error: OpenIddictConstants.Errors.AccessDenied,
                description: "This account has been banned.");
            return;
        }

        if (profile is { IsDeleted: true })
        {
            context.Reject(
                error: OpenIddictConstants.Errors.AccessDenied,
                description: "This account has been deactivated.");
            return;
        }

        if (!user.EmailConfirmed)
        {
            context.Reject(
                error: OpenIddictConstants.Errors.AccessDenied,
                description: "Email address is not confirmed.");
            return;
        }

        // The badge shows the admin's rights — the owner's too, who is never shown as anything but an admin.
        var roles = await userManager.GetRolesAsync(user);
        await sender.Send(new SyncAdminBadgeCommand(user.Id, AccountRoles.RoleOf(roles).HoldsAdminRights()));

        // Granted = requested ∩ allowed for the client (OpenIddict has checked it) ∩ allowed for the account.
        var requested = context.Request.GetScopes();
        var notAllowed = ScopeGrant.NotAllowed(requested, roles);
        if (notAllowed.Count > 0)
        {
            context.Reject(
                error: OpenIddictConstants.Errors.AccessDenied,
                description: $"This account may not be granted {string.Join(' ', notAllowed)}.");
            return;
        }

        context.SignIn(CreatePrincipal(user, requested));
    }

    private static ClaimsPrincipal CreatePrincipal(IdentityUser<Guid> user, IEnumerable<string> scopes)
    {
        var identity = new ClaimsIdentity(
            authenticationType: OpenIddictServerAspNetCoreDefaults.AuthenticationScheme,
            nameType: OpenIddictConstants.Claims.Name,
            roleType: OpenIddictConstants.Claims.Role);

        identity.SetClaim(OpenIddictConstants.Claims.Subject, user.Id.ToString());
        identity.SetClaim(OpenIddictConstants.Claims.Name, user.UserName ?? user.Email ?? user.Id.ToString());
        identity.SetClaim(OpenIddictConstants.Claims.Email, user.Email ?? string.Empty);

        // SetScopes (not a raw "scope" claim) so OpenIddict tracks offline_access and
        // issues a refresh token.
        identity.SetScopes(scopes);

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
