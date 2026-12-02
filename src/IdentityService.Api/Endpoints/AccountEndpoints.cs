using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Platform.Shared.Security;
using Platform.Shared.Web;
using TurnBasedGame.IdentityService.Api.Pages;
using TurnBasedGame.IdentityService.Application.Abstractions;
using TurnBasedGame.IdentityService.Application.Auth;
using TurnBasedGame.IdentityService.Application.Commands.ChangePassword;
using TurnBasedGame.IdentityService.Application.Commands.ConfirmEmailChange;
using TurnBasedGame.IdentityService.Application.Commands.RequestEmailChange;
using TurnBasedGame.IdentityService.Infrastructure.Auth;

namespace TurnBasedGame.IdentityService.Api.Endpoints;

/// <summary>
/// The pages of one's own account, for the person signed in here (<see cref="IdentityPolicies.SignedInHere"/>) — never
/// an app: what an account signs in with — its password, its e-mail address — changes only on this service's pages. A
/// browser without the sign-in is led to the sign-in page, which returns it here.
/// </summary>
public static class AccountEndpoints
{
    public static IEndpointRouteBuilder MapAccountEndpoints(this IEndpointRouteBuilder app)
    {
        var pages = app.MapAccountPages();

        pages.MapGet(PageLinks.ChangePassword, (bool? changed, IOptions<AuthOptions> options) =>
                PasswordPage(options, changed == true, []))
            .RequireAuthorization(IdentityPolicies.SignedInHere);

        // A wrong current password is a guess like a wrong password at the sign-in: the same limit per network.
        pages.MapPost(PageLinks.ChangePassword, ChangePassword)
            .RequireAuthorization(IdentityPolicies.SignedInHere)
            .RequireRateLimiting(AttemptLimits.SignIn);

        pages.MapGet(PageLinks.ChangeEmail, OpenEmailPage)
            .RequireAuthorization(IdentityPolicies.SignedInHere);

        // It takes the current password too: the same limit as the sign-in. The emails it sends have a cooldown of their own.
        pages.MapPost(PageLinks.ChangeEmail, RequestEmailChange)
            .RequireAuthorization(IdentityPolicies.SignedInHere)
            .RequireRateLimiting(AttemptLimits.SignIn);

        // The link to a new address works signed in to its account: an address mistyped into someone else's mailbox, or a
        // link that leaked, changes nothing without the account's own sign-in.
        pages.MapGet(PageLinks.ConfirmEmailChange, OpenEmailChangeLink)
            .RequireAuthorization(IdentityPolicies.SignedInHere);

        // It changes what the account signs in with, as a reset link does: the same limit as the sign-in.
        pages.MapPost(PageLinks.ConfirmEmailChange, ConfirmEmailChange)
            .RequireAuthorization(IdentityPolicies.SignedInHere)
            .RequireRateLimiting(AttemptLimits.SignIn);

        return app;
    }

    private static async Task<IResult> ChangePassword(
        [FromForm] string? currentPassword,
        [FromForm] string? newPassword,
        HttpContext http,
        IUserContext caller,
        IValidator<ChangePasswordCommand> validator,
        IMediator mediator,
        UserManager<IdentityUser<Guid>> users,
        SignInManager<IdentityUser<Guid>> signIns,
        IOptions<AuthOptions> options,
        CancellationToken ct)
    {
        var accountId = caller.RequireUserId();
        var command = new ChangePasswordCommand(
            accountId, currentPassword ?? string.Empty, newPassword ?? string.Empty, ClientNetworks.OfRequest(http));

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
        await signIns.RenewSignInAsync(account);

        return Results.Redirect(PageLinks.ToChangePassword(changed: true));
    }

    private static async Task<IResult> OpenEmailPage(
        bool? sent, bool? changed, IUserContext caller, IAccountService accounts, IOptions<AuthOptions> options, CancellationToken ct) =>
        EmailPage(await accounts.GetEmailAsync(caller.RequireUserId(), ct), options, sent == true, changed == true, []);

    private static async Task<IResult> RequestEmailChange(
        [FromForm] string? newEmail,
        [FromForm] string? currentPassword,
        HttpContext http,
        IUserContext caller,
        IValidator<RequestEmailChangeCommand> validator,
        IMediator mediator,
        IAccountService accounts,
        IOptions<AuthOptions> options,
        CancellationToken ct)
    {
        var accountId = caller.RequireUserId();
        var command = new RequestEmailChangeCommand(
            accountId, newEmail?.Trim() ?? string.Empty, currentPassword ?? string.Empty, ClientNetworks.OfRequest(http));

        // The page shows what is wrong next to the form; the validation behaviour behind the mediator stays the guard
        // for any other caller.
        var validation = await validator.ValidateAsync(command, ct);
        var errors = validation.IsValid
            ? (await mediator.Send(command, ct)).Errors.Select(e => e.Message).ToList()
            : validation.Errors.Select(e => e.ErrorMessage).ToList();

        // The same answer whatever account holds the new address: a taken one gets no email, and reads as a free one.
        return errors.Count == 0
            ? Results.Redirect(PageLinks.ToChangeEmail(sent: true))
            : EmailPage(await accounts.GetEmailAsync(accountId, ct), options, sent: false, changed: false, errors, StatusCodes.Status400BadRequest);
    }

    private static async Task<IResult> OpenEmailChangeLink(
        string? email, string? token, IUserContext caller, IAccountService accounts, CancellationToken ct) =>
        !string.IsNullOrEmpty(email) && !string.IsNullOrEmpty(token)
            && await accounts.IsEmailChangeTokenValidAsync(caller.RequireUserId(), email, token, ct)
            ? new RazorComponentResult<ConfirmEmailChangePage>(new { NewEmail = email, Token = token })
            : EmailChangeLinkFailed();

    private static async Task<IResult> ConfirmEmailChange(
        [FromForm] string? email,
        [FromForm] string? token,
        IUserContext caller,
        IMediator mediator,
        UserManager<IdentityUser<Guid>> users,
        SignInManager<IdentityUser<Guid>> signIns,
        CancellationToken ct)
    {
        var accountId = caller.RequireUserId();
        if (string.IsNullOrEmpty(email) || string.IsNullOrEmpty(token))
        {
            return EmailChangeLinkFailed();
        }

        // Whatever refuses it — the token, the account, the address taken since — the link is what does not work.
        var result = await mediator.Send(new ConfirmEmailChangeCommand(accountId, email, token), ct);
        if (result.IsFailure)
        {
            return EmailChangeLinkFailed();
        }

        // The change ended every sign-in of the account here, this browser's too: it is issued anew under the new stamp.
        var account = await users.FindByIdAsync(accountId.ToString())
            ?? throw new InvalidOperationException($"The account {accountId} that changed its e-mail address does not exist.");
        await signIns.RenewSignInAsync(account);

        return Results.Redirect(PageLinks.ToChangeEmail(changed: true));
    }

    private static RazorComponentResult EmailPage(
        string currentEmail, IOptions<AuthOptions> options, bool sent, bool changed, IReadOnlyList<string> errors,
        int statusCode = StatusCodes.Status200OK) =>
        new RazorComponentResult<ChangeEmailPage>(new
        {
            CurrentEmail = currentEmail,
            Sent = sent,
            Changed = changed,
            Errors = errors,
            AppUrl = options.Value.DefaultReturnUrl
        })
        {
            StatusCode = statusCode
        };

    private static RazorComponentResult EmailChangeLinkFailed() =>
        new RazorComponentResult<EmailChangeLinkFailedPage>
        {
            StatusCode = StatusCodes.Status400BadRequest
        };

    private static RazorComponentResult PasswordPage(
        IOptions<AuthOptions> options, bool changed, IReadOnlyList<string> errors, int statusCode = StatusCodes.Status200OK) =>
        new RazorComponentResult<ChangePasswordPage>(new { Changed = changed, Errors = errors, AppUrl = options.Value.DefaultReturnUrl })
        {
            StatusCode = statusCode
        };
}
