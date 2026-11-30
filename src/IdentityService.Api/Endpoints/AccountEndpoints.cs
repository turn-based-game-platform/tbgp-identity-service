using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Platform.Shared.Security;
using TurnBasedGame.IdentityService.Api.Pages;
using TurnBasedGame.IdentityService.Application.Auth;
using TurnBasedGame.IdentityService.Application.Commands.ChangePassword;
using TurnBasedGame.IdentityService.Infrastructure.Auth;

namespace TurnBasedGame.IdentityService.Api.Endpoints;

/// <summary>
/// The pages of one's own account, for the person signed in here (<see cref="IdentityPolicies.SignedInHere"/>) — never
/// an app: what an account signs in with changes only on this service's pages. A browser without the sign-in is led to
/// the sign-in page, which returns it here.
/// </summary>
public static class AccountEndpoints
{
    public static IEndpointRouteBuilder MapAccountEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet(PageLinks.ChangePassword, (bool? changed, IOptions<AuthOptions> options) =>
                PasswordPage(options, changed == true, []))
            .RequireAuthorization(IdentityPolicies.SignedInHere);

        // A wrong current password is a guess like a wrong password at the sign-in: the same limit per address.
        app.MapPost(PageLinks.ChangePassword, ChangePassword)
            .RequireAuthorization(IdentityPolicies.SignedInHere)
            .RequireRateLimiting(AttemptLimits.SignIn);

        return app;
    }

    private static async Task<IResult> ChangePassword(
        [FromForm] string? currentPassword,
        [FromForm] string? newPassword,
        IUserContext caller,
        IValidator<ChangePasswordCommand> validator,
        IMediator mediator,
        UserManager<IdentityUser<Guid>> users,
        SignInManager<IdentityUser<Guid>> signIns,
        IOptions<AuthOptions> options,
        CancellationToken ct)
    {
        var accountId = caller.RequireUserId();
        var command = new ChangePasswordCommand(accountId, currentPassword ?? string.Empty, newPassword ?? string.Empty);

        // The page shows what is wrong next to the form; the validation behaviour behind the mediator stays the guard
        // for any other caller.
        var validation = await validator.ValidateAsync(command, ct);
        if (!validation.IsValid)
        {
            return PasswordPage(options, changed: false, validation.Errors.Select(e => e.ErrorMessage).ToList(), StatusCodes.Status400BadRequest);
        }

        var result = await mediator.Send(command, ct);
        if (result.IsFailure)
        {
            return PasswordPage(options, changed: false, result.Errors.Select(e => e.Message).ToList(), StatusCodes.Status400BadRequest);
        }

        // The change ended every sign-in of the account here, this browser's too: it is issued anew under the new stamp.
        var account = await users.FindByIdAsync(accountId.ToString())
            ?? throw new InvalidOperationException($"The account {accountId} that changed its password does not exist.");
        await signIns.RefreshSignInAsync(account);

        return Results.Redirect(PageLinks.ToChangePassword(changed: true));
    }

    private static RazorComponentResult PasswordPage(
        IOptions<AuthOptions> options, bool changed, IReadOnlyList<string> errors, int statusCode = StatusCodes.Status200OK) =>
        new RazorComponentResult<ChangePasswordPage>(new { Changed = changed, Errors = errors, AppUrl = options.Value.DefaultReturnUrl })
        {
            StatusCode = statusCode
        };
}
