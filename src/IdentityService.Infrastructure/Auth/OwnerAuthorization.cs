using Microsoft.AspNetCore.Authorization;
using OpenIddict.Abstractions;
using Platform.Shared.Security;
using TurnBasedGame.IdentityService.Application.Abstractions;
using TurnBasedGame.IdentityService.Domain.Entities;

namespace TurnBasedGame.IdentityService.Infrastructure.Auth;

/// <summary>The authorization policies this service adds to the platform's (<see cref="PlatformPolicies"/>).</summary>
public static class IdentityPolicies
{
    /// <summary>
    /// The owner's actions — managing the admins and the email templates: the admin scope (the call came through the admin
    /// app) and the owner role, read from this service's own account store on every call, so a token never outlives the
    /// role.
    /// </summary>
    public const string Owner = "identity.owner";

    /// <summary>
    /// The pages of one's own account: the person signed in here — this service's own sign-in cookie, checked against the
    /// account's security stamp — never an app's token; without the sign-in the browser is led to the sign-in page.
    /// </summary>
    public const string SignedInHere = "identity.signed-in-here";
}

/// <summary>The caller holds the owner role in the account system at the time of the call.</summary>
public sealed class OwnerRequirement : IAuthorizationRequirement;

/// <summary>
/// Reads the caller's role from the account store rather than from the token: owner-ness lives only in this service,
/// which owns the roles (the other services decide on scopes alone). Two reads by the account's id, on a rare action.
/// </summary>
public sealed class OwnerAuthorizationHandler(IAccountService accounts) : AuthorizationHandler<OwnerRequirement>
{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, OwnerRequirement requirement)
    {
        var subject = context.User.FindFirst(OpenIddictConstants.Claims.Subject)?.Value;
        if (Guid.TryParse(subject, out var userId) && await accounts.GetRoleAsync(userId) == AccountRole.Owner)
        {
            context.Succeed(requirement);
        }
    }
}
