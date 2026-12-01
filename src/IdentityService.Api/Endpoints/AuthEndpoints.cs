using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using TurnBasedGame.IdentityService.Api.Pages;
using TurnBasedGame.IdentityService.Application.Abstractions;
using TurnBasedGame.IdentityService.Application.Auth;
using TurnBasedGame.IdentityService.Domain.Errors;

namespace TurnBasedGame.IdentityService.Api.Endpoints;

/// <summary>
/// The sign-in page of the Identity Service's own cookie session. The BFF redirects the browser here for the
/// Authorization Code flow; after a successful sign-in the browser is redirected back to the authorize endpoint (via
/// returnUrl). The session ends at the end session endpoint (<see cref="Infrastructure.Auth.EndSessionRequestHandler"/>),
/// where a BFF's sign-out sends the browser.
/// </summary>
public static class AuthEndpoints
{
    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet(PageLinks.Login, (string? returnUrl, bool? confirmed, bool? reset) =>
            new RazorComponentResult<LoginPage>(new { ReturnUrl = ReturnUrls.Local(returnUrl), Confirmed = confirmed == true, Reset = reset == true }))
            .AllowAnonymous();

        app.MapPost(PageLinks.Login, Login).AllowAnonymous().RequireRateLimiting(AttemptLimits.SignIn);

        // A sign-in with a passkey: its options, then what the device signed — the same limit as the sign-in.
        app.MapPost(PageLinks.PasskeyRequestOptions, async (IAccountPasskeys passkeys, CancellationToken ct) =>
                TypedResults.Content(await passkeys.MakeRequestOptionsAsync(ct), "application/json"))
            .AllowAnonymous()
            .RequireRateLimiting(AttemptLimits.SignIn);
        app.MapPost(PageLinks.PasskeySignIn, PasskeySignIn).AllowAnonymous().RequireRateLimiting(AttemptLimits.SignIn);

        return app;
    }

    private static async Task<IResult> PasskeySignIn(
        [FromForm] string? credentialJson,
        [FromForm] string? returnUrl,
        HttpContext httpContext,
        IAccountPasskeys passkeys,
        UserManager<IdentityUser<Guid>> userManager,
        IUserClaimsPrincipalFactory<IdentityUser<Guid>> principals,
        IOptions<AuthOptions> options,
        CancellationToken ct)
    {
        var local = ReturnUrls.Local(returnUrl);
        var result = string.IsNullOrEmpty(credentialJson)
            ? DomainErrors.Account.PasskeySignInFailed()
            : await passkeys.SignInAsync(credentialJson, ct);
        if (result.IsFailure || await userManager.FindByIdAsync(result.Value.ToString()) is not { } user)
        {
            return Failed(local, email: string.Empty, result.IsFailure ? result.Errors[0].Message : DomainErrors.Account.PasskeySignInFailed().Message, offerResend: false);
        }

        await httpContext.SignInAsync(
            IdentityConstants.ApplicationScheme,
            await principals.CreateAsync(user),
            new AuthenticationProperties { IsPersistent = false });

        return local is null ? Results.Redirect(options.Value.DefaultReturnUrl) : Results.LocalRedirect(local);
    }

    private static async Task<IResult> Login(
        [FromForm] string email,
        [FromForm] string password,
        [FromForm] string? returnUrl,
        HttpContext httpContext,
        IAccountService accountService,
        UserManager<IdentityUser<Guid>> userManager,
        IUserClaimsPrincipalFactory<IdentityUser<Guid>> principals,
        IOptions<AuthOptions> options,
        CancellationToken ct)
    {
        var local = ReturnUrls.Local(returnUrl);

        var result = await accountService.ValidateLoginAsync(email, password, ct);
        if (result.IsFailure)
        {
            // Past a wrong address or password the gate says what stops the account (the password was right).
            var error = result.Errors[0];
            return Failed(local, email, error.Message, offerResend: error.Code == DomainErrors.Account.EmailNotConfirmed().Code);
        }

        var user = await userManager.FindByIdAsync(result.Value.ToString());
        if (user is null)
        {
            return Failed(local, email, DomainErrors.Account.InvalidCredentials().Message, offerResend: false);
        }

        // Identity's own principal carries the account's security stamp, which the cookie is checked against at every use.
        await httpContext.SignInAsync(
            IdentityConstants.ApplicationScheme,
            await principals.CreateAsync(user),
            new AuthenticationProperties { IsPersistent = false });

        return local is null ? Results.Redirect(options.Value.DefaultReturnUrl) : Results.LocalRedirect(local);
    }

    private static RazorComponentResult Failed(string? returnUrl, string email, string error, bool offerResend) =>
        new RazorComponentResult<LoginPage>(new { ReturnUrl = returnUrl, Email = email, Error = error, OfferResend = offerResend })
        {
            StatusCode = StatusCodes.Status400BadRequest
        };
}
