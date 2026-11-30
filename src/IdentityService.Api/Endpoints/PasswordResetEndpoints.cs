using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using TurnBasedGame.IdentityService.Api.Pages;
using TurnBasedGame.IdentityService.Application.Abstractions;
using TurnBasedGame.IdentityService.Application.Commands.RequestPasswordReset;
using TurnBasedGame.IdentityService.Application.Commands.ResetPassword;
using TurnBasedGame.IdentityService.Domain.Errors;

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
        app.MapGet(PageLinks.ForgotPassword, (string? returnUrl) =>
            new RazorComponentResult<ForgotPasswordPage>(new { ReturnUrl = ReturnUrls.Local(returnUrl) }))
            .AllowAnonymous();

        // It sends an email to an address the visitor names, as the registration does: the same limit.
        app.MapPost(PageLinks.ForgotPassword, ForgotPassword).AllowAnonymous().RequireRateLimiting(AttemptLimits.Registration);

        app.MapGet(PageLinks.ForgotPasswordSent, (string? returnUrl) =>
            new RazorComponentResult<ForgotPasswordSentPage>(new { ReturnUrl = ReturnUrls.Local(returnUrl) }))
            .AllowAnonymous();

        app.MapGet(PageLinks.ResetPassword, OpenResetLink).AllowAnonymous();

        // It sets a password, as the sign-in tries one: the same limit.
        app.MapPost(PageLinks.ResetPassword, ResetPassword).AllowAnonymous().RequireRateLimiting(AttemptLimits.SignIn);

        return app;
    }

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
