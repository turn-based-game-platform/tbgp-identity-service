using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using TurnBasedGame.IdentityService.Api.Pages;
using TurnBasedGame.IdentityService.Application.Commands.ConfirmEmail;
using TurnBasedGame.IdentityService.Application.Commands.Register;
using TurnBasedGame.IdentityService.Application.Commands.ResendConfirmation;

namespace TurnBasedGame.IdentityService.Api.Endpoints;

/// <summary>
/// Registration and email confirmation, as pages of this service — like the sign-in page, so a password never
/// passes through an app. Register → "check your email" (with a form to send the email again) → the link in the
/// email confirms (a GET, harmless to repeat) → sign-in, carrying the return address all the way through.
/// </summary>
public static class RegistrationEndpoints
{
    public static IEndpointRouteBuilder MapRegistrationEndpoints(this IEndpointRouteBuilder app)
    {
        var pages = app.MapAccountPages();

        pages.MapGet(PageLinks.Register, (string? returnUrl) =>
            new RazorComponentResult<RegisterPage>(new { ReturnUrl = ReturnUrls.Local(returnUrl) }))
            .AllowAnonymous();

        pages.MapPost(PageLinks.Register, Register).AllowAnonymous().RequireRateLimiting(AttemptLimits.Registration);

        pages.MapGet(PageLinks.RegisterSent, (string? returnUrl, bool? resent) =>
            new RazorComponentResult<RegisterSentPage>(new { ReturnUrl = ReturnUrls.Local(returnUrl), Resent = resent == true }))
            .AllowAnonymous();

        pages.MapPost(PageLinks.ResendConfirmation, ResendConfirmation).AllowAnonymous().RequireRateLimiting(AttemptLimits.Registration);
        pages.MapGet(PageLinks.ConfirmEmail, ConfirmEmail).AllowAnonymous();

        return app;
    }

    private static async Task<IResult> Register(
        [FromForm] string? email,
        [FromForm] string? password,
        [FromForm] string? nickname,
        [FromForm] string? returnUrl,
        IValidator<RegisterCommand> validator,
        IMediator mediator,
        CancellationToken ct)
    {
        var command = new RegisterCommand(email ?? string.Empty, password ?? string.Empty, nickname ?? string.Empty, ReturnUrls.Local(returnUrl));

        // The page shows what is wrong next to the form; the validation behaviour behind the mediator stays the
        // guard for any other caller.
        var validation = await validator.ValidateAsync(command, ct);
        if (!validation.IsValid)
        {
            return RegisterAgain(command, validation.Errors.Select(e => e.ErrorMessage));
        }

        var result = await mediator.Send(command, ct);
        return result.IsSuccess
            ? Results.Redirect(PageLinks.ToRegisterSent(command.ReturnUrl))
            : RegisterAgain(command, result.Errors.Select(e => e.Message));
    }

    private static RazorComponentResult RegisterAgain(RegisterCommand command, IEnumerable<string> errors) =>
        new RazorComponentResult<RegisterPage>(new
        {
            command.ReturnUrl,
            command.Email,
            command.Nickname,
            Errors = errors.ToList()
        })
        {
            StatusCode = StatusCodes.Status400BadRequest
        };

    private static async Task<IResult> ResendConfirmation(
        [FromForm] string? email, [FromForm] string? returnUrl, IMediator mediator, CancellationToken ct)
    {
        var local = ReturnUrls.Local(returnUrl);
        await mediator.Send(new ResendConfirmationCommand(email, local), ct);

        // The same answer whatever happened to the address: it reveals nothing about accounts.
        return Results.Redirect(PageLinks.ToRegisterSent(local, resent: true));
    }

    private static async Task<IResult> ConfirmEmail(
        string? userId, string? token, string? returnUrl, IMediator mediator, CancellationToken ct)
    {
        var local = ReturnUrls.Local(returnUrl);
        if (!Guid.TryParse(userId, out var id) || id == Guid.Empty || string.IsNullOrEmpty(token))
        {
            return ConfirmationFailed(local);
        }

        var result = await mediator.Send(new ConfirmEmailCommand(id, token), ct);
        return result.IsSuccess
            ? Results.Redirect(PageLinks.ToLogin(local, confirmed: true))
            : ConfirmationFailed(local);
    }

    private static RazorComponentResult ConfirmationFailed(string? returnUrl) =>
        new RazorComponentResult<ConfirmEmailFailedPage>(new { ReturnUrl = returnUrl })
        {
            StatusCode = StatusCodes.Status400BadRequest
        };
}
