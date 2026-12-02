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
    ISender sender,
    TimeProvider clock)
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

        var signIn = (await httpContext.AuthenticateAsync(IdentityConstants.ApplicationScheme))?.Principal;
        var user = signIn is null ? null : await userManager.GetUserAsync(signIn);

        // A sign-in the app asks to be made anew — prompt=login, or one older than max_age (OpenID Connect Core 3.1.2.1)
        // — counts as none: OpenIddict checks the values, this applies them.
        if (signIn is null || user is null || AsksForANewSignIn(context.Request, signIn, clock.GetUtcNow()))
        {
            if (context.Request.HasPromptValue(OpenIddictConstants.PromptValues.None))
            {
                // The app asked to show no page (OpenID Connect Core 3.1.2.6): without a sign-in that does, it is told so.
                context.Reject(
                    error: OpenIddictConstants.Errors.LoginRequired,
                    description: "The user is not signed in.");
                return;
            }

            // The cookie's own challenge leads to the sign-in page, which returns to this authorize request (a local path
            // — the pages follow nothing else); rejecting with LoginRequired would bounce straight back to the app with an
            // error, which is not the interactive sign-in.
            await httpContext.ChallengeAsync(
                IdentityConstants.ApplicationScheme,
                new AuthenticationProperties { RedirectUri = ReturnAfterSignIn(httpContext.Request, context.Request) });
            context.HandleRequest();
            return;
        }

        // Include deactivated profiles (hidden by the query filter) so the gate can reject them.
        var profile = await profiles.GetForSignInAsync(user.Id, httpContext.RequestAborted);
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

        // Granted = requested ∩ allowed for the client (OpenIddict has checked it) ∩ allowed for the account and its sign-in.
        var requested = context.Request.GetScopes();
        var notAllowed = ScopeGrant.NotAllowed(requested, roles, SignInClaims.MethodOf(signIn));
        if (notAllowed.Count > 0)
        {
            context.Reject(
                error: OpenIddictConstants.Errors.AccessDenied,
                description: $"This sign-in may not be granted {string.Join(' ', notAllowed)}: it takes admin rights and a passkey.");
            return;
        }

        context.SignIn(CreatePrincipal(user, requested, signIn));
    }

    /// <summary>
    /// Whether the app asks for a sign-in made anew — <c>prompt=login</c> — or for one younger than <c>max_age</c>
    /// seconds, which a sign-in that does not say when it was made is not.
    /// </summary>
    private static bool AsksForANewSignIn(OpenIddictRequest request, ClaimsPrincipal signIn, DateTimeOffset now) =>
        request.HasPromptValue(OpenIddictConstants.PromptValues.Login)
        || request.MaxAge is { } maxAge
            && (SignInClaims.TimeOf(signIn) is not { } signedInAt || now - signedInAt > TimeSpan.FromSeconds(maxAge));

    /// <summary>
    /// Where the sign-in page returns: this authorize request — without <c>login</c> in its prompt when it has one, or the
    /// sign-in it asked for would be asked for once more; otherwise as it came (the challenge's own default, null).
    /// </summary>
    private static string? ReturnAfterSignIn(HttpRequest http, OpenIddictRequest request)
    {
        if (!request.HasPromptValue(OpenIddictConstants.PromptValues.Login))
        {
            return null;
        }

        var parameters = (http.HasFormContentType ? http.Form.AsEnumerable() : http.Query.AsEnumerable())
            .Where(parameter => parameter.Key != OpenIddictConstants.Parameters.Prompt)
            .ToList();
        var prompt = string.Join(' ', request.GetPromptValues().Remove(OpenIddictConstants.PromptValues.Login));
        if (prompt.Length > 0)
        {
            parameters.Add(new(OpenIddictConstants.Parameters.Prompt, prompt));
        }

        return http.PathBase + http.Path + QueryString.Create(parameters);
    }

    /// <summary>
    /// The principal of the code, and so of the tokens: the account, its scopes, and how and when it signed in here
    /// (<see cref="SignInClaims"/>) — kept through every refresh, which restores this principal from the refresh token.
    /// </summary>
    private static ClaimsPrincipal CreatePrincipal(IdentityUser<Guid> user, IEnumerable<string> scopes, ClaimsPrincipal signIn)
    {
        var identity = new ClaimsIdentity(
            authenticationType: OpenIddictServerAspNetCoreDefaults.AuthenticationScheme,
            nameType: OpenIddictConstants.Claims.Name,
            roleType: OpenIddictConstants.Claims.Role);

        identity.SetClaim(OpenIddictConstants.Claims.Subject, user.Id.ToString());
        // The account's name is its id; the apps show its address.
        identity.SetClaim(OpenIddictConstants.Claims.Name, user.Email ?? user.Id.ToString());
        identity.SetClaim(OpenIddictConstants.Claims.Email, user.Email ?? string.Empty);

        // How and when the sign-in here was made — the identity token's, where OpenID Connect defines them (OpenIddict writes
        // amr there as the array it must be); the code and the refresh token keep the whole principal.
        identity.SetClaim(OpenIddictConstants.Claims.AuthenticationMethodReference, SignInClaims.MethodOf(signIn));
        identity.SetClaim(OpenIddictConstants.Claims.AuthenticationTime, SignInClaims.TimeOf(signIn)?.ToUnixTimeSeconds());

        // SetScopes (not a raw "scope" claim) so OpenIddict tracks offline_access and
        // issues a refresh token.
        identity.SetScopes(scopes);

        identity.SetDestinations(static claim => claim.Type switch
        {
            OpenIddictConstants.Claims.Name or OpenIddictConstants.Claims.Email
                => [OpenIddictConstants.Destinations.AccessToken, OpenIddictConstants.Destinations.IdentityToken],
            OpenIddictConstants.Claims.AuthenticationMethodReference or OpenIddictConstants.Claims.AuthenticationTime
                => [OpenIddictConstants.Destinations.IdentityToken],
            _ => [OpenIddictConstants.Destinations.AccessToken]
        });

        var principal = new ClaimsPrincipal(identity);
        principal.SetAudiences("turn-based-game-platform");
        return principal;
    }
}
