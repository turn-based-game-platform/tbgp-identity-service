using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using TurnBasedGame.IdentityService.Api.Pages;
using TurnBasedGame.IdentityService.Application.Abstractions;
using TurnBasedGame.IdentityService.Application.Commands.RequestPasswordReset;
using TurnBasedGame.IdentityService.Application.Commands.ResetPassword;
using TurnBasedGame.IdentityService.Application.Commands.RevertEmailChange;
using TurnBasedGame.IdentityService.Domain.Errors;
using TurnBasedGame.IdentityService.Domain.Repositories;

namespace TurnBasedGame.IdentityService.Api.Endpoints;

/// <summary>
/// A forgotten password, as pages of this service: "forgot your password" (an address) → "check your email" (the same
/// answer whatever the address) → the emailed link opens the reset page → a new password → the sign-in, carrying the return
/// address all the way through. A link that does not work says only that, whatever the account behind it.
/// </summary>
public static class PasswordResetEndpoints
{
    public static IEndpointRouteBuilder MapPasswordResetEndpoints(this IEndpointRouteBuilder app)
    {
        var pages = app.MapAccountPages();

        pages.MapGet(PageLinks.ForgotPassword, (string? returnUrl) =>
            new RazorComponentResult<ForgotPasswordPage>(new { ReturnUrl = ReturnUrls.Local(returnUrl) }))
            .AllowAnonymous();

        // It sends an email to an address the visitor names, as the registration does: the same limit.
        pages.MapPost(PageLinks.ForgotPassword, ForgotPassword).AllowAnonymous().RequireRateLimiting(AttemptLimits.Registration);

        pages.MapGet(PageLinks.ForgotPasswordSent, (string? returnUrl) =>
            new RazorComponentResult<ForgotPasswordSentPage>(new { ReturnUrl = ReturnUrls.Local(returnUrl) }))
            .AllowAnonymous();

        pages.MapGet(PageLinks.ResetPassword, OpenResetLink).AllowAnonymous();

        // It sets a password, as the sign-in tries one: the same limit.
        pages.MapPost(PageLinks.ResetPassword, ResetPassword).AllowAnonymous().RequireRateLimiting(AttemptLimits.SignIn);

        // The way back of an e-mail change: no sign-in asked — whoever changed the address may have changed the password.
        // Opening it changes nothing (a mail scanner opens links); it sets a password, so it shares the sign-in's limit.
        pages.MapGet(PageLinks.EmailRevert, OpenRevertLink).AllowAnonymous();
        pages.MapPost(PageLinks.EmailRevert, RevertEmail).AllowAnonymous().RequireRateLimiting(AttemptLimits.SignIn);

        return app;
    }

    private static async Task<IResult> OpenRevertLink(
        Guid? id, string? token, IEmailChangeRevertRepository reverts, TimeProvider clock, CancellationToken ct) =>
        id is { } revertId && !string.IsNullOrEmpty(token)
        && await reverts.GetByIdAsync(revertId, ct) is { } revert && revert.Opens(token, clock.GetUtcNow().UtcDateTime)
            ? RevertPage(revertId, token, [], StatusCodes.Status200OK)
            : RevertFailed();

    private static async Task<IResult> RevertEmail(
        [FromForm] Guid? id,
        [FromForm] string? token,
        [FromForm] string? newPassword,
        IValidator<RevertEmailChangeCommand> validator,
        IMediator mediator,
        CancellationToken ct)
    {
        if (id is not { } revertId || string.IsNullOrEmpty(token))
        {
            return RevertFailed();
        }

        var command = new RevertEmailChangeCommand(revertId, token, newPassword ?? string.Empty);
        var validation = await validator.ValidateAsync(command, ct);
        if (!validation.IsValid)
        {
            return RevertPage(revertId, token, [.. validation.Errors.Select(e => e.ErrorMessage)], StatusCodes.Status400BadRequest);
        }

        var result = await mediator.Send(command, ct);
        if (result.IsSuccess)
        {
            return Results.Redirect(PageLinks.ToLogin(null));
        }

        return result.Errors.Any(e => e.Code == DomainErrors.Account.InvalidEmailChangeLink().Code)
            ? RevertFailed()
            : RevertPage(revertId, token, [.. result.Errors.Select(e => e.Message)], StatusCodes.Status400BadRequest);
    }

    private static RazorComponentResult RevertPage(Guid id, string token, IReadOnlyList<string> errors, int statusCode) =>
        new RazorComponentResult<EmailRevertPage>(new { Id = id, Token = token, Errors = errors }) { StatusCode = statusCode };

    private static RazorComponentResult RevertFailed() =>
        new RazorComponentResult<EmailRevertLinkFailedPage>() { StatusCode = StatusCodes.Status400BadRequest };

    private static async Task<IResult> ForgotPassword(
        [FromForm] string? email, [FromForm] string? returnUrl, IMediator mediator, CancellationToken ct)
    {
        var local = ReturnUrls.Local(returnUrl);
        await mediator.Send(new RequestPasswordResetCommand(email, local), ct);

        // The same answer whatever happened to the address: it reveals nothing about accounts.
        return Results.Redirect(PageLinks.ToForgotPasswordSent(local));
    }

    private static async Task<IResult> OpenResetLink(
        string? userId, string? token, string? returnUrl, IAccountService accounts, CancellationToken ct)
    {
        var local = ReturnUrls.Local(returnUrl);
        return Guid.TryParse(userId, out var id) && !string.IsNullOrEmpty(token) && await accounts.IsPasswordResetTokenValidAsync(id, token, ct)
            ? ResetPage(id, token, local, [], StatusCodes.Status200OK)
            : LinkFailed(local);
    }

    private static async Task<IResult> ResetPassword(
        [FromForm] string? userId,
        [FromForm] string? token,
        [FromForm] string? newPassword,
        [FromForm] string? returnUrl,
        IValidator<ResetPasswordCommand> validator,
        IMediator mediator,
        CancellationToken ct)
    {
        var local = ReturnUrls.Local(returnUrl);
        if (!Guid.TryParse(userId, out var id) || string.IsNullOrEmpty(token))
        {
            return LinkFailed(local);
        }

        var command = new ResetPasswordCommand(id, token, newPassword ?? string.Empty);

        // The page shows what is wrong next to the form; the validation behaviour behind the mediator stays the guard
        // for any other caller.
        var validation = await validator.ValidateAsync(command, ct);
        if (!validation.IsValid)
        {
            return ResetPage(id, token, local, [.. validation.Errors.Select(e => e.ErrorMessage)], StatusCodes.Status400BadRequest);
        }

        var result = await mediator.Send(command, ct);
        if (result.IsSuccess)
        {
            return Results.Redirect(PageLinks.ToLogin(local, reset: true));
        }

        return result.Errors.Any(e => e.Code == DomainErrors.Account.InvalidResetLink().Code)
            ? LinkFailed(local)
            : ResetPage(id, token, local, [.. result.Errors.Select(e => e.Message)], StatusCodes.Status400BadRequest);
    }

    private static RazorComponentResult ResetPage(Guid userId, string token, string? returnUrl, IReadOnlyList<string> errors, int statusCode) =>
        new RazorComponentResult<ResetPasswordPage>(new { UserId = userId, Token = token, ReturnUrl = returnUrl, Errors = errors })
        {
            StatusCode = statusCode
        };

    private static RazorComponentResult LinkFailed(string? returnUrl) =>
        new RazorComponentResult<ResetLinkFailedPage>(new { ReturnUrl = returnUrl })
        {
            StatusCode = StatusCodes.Status400BadRequest
        };
}
