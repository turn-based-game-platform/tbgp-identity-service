using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Platform.Shared.Web;
using TurnBasedGame.IdentityService.Api.Pages;
using TurnBasedGame.IdentityService.Application.Abstractions;
using TurnBasedGame.IdentityService.Application.Auth;
using TurnBasedGame.IdentityService.Domain.Errors;
using TurnBasedGame.IdentityService.Infrastructure.Auth;

namespace TurnBasedGame.IdentityService.Api.Endpoints;

/// <summary>
/// The sign-in page of the Identity Service's own cookie session, by a password or a passkey: the cookie's challenge — at
/// the authorize endpoint or an account page — leads the browser here, and a sign-in returns it there (returnUrl; without
/// one, to <see cref="AuthOptions.DefaultReturnUrl"/>). The session ends at the end session endpoint
/// (<see cref="Infrastructure.Auth.EndSessionRequestHandler"/>), where a BFF's sign-out sends the browser.
/// </summary>
public static class AuthEndpoints
{
    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var pages = app.MapAccountPages();

        pages.MapGet(PageLinks.Login, (string? returnUrl, bool? confirmed, bool? reset) =>
            new RazorComponentResult<LoginPage>(new { ReturnUrl = ReturnUrls.Local(returnUrl), Confirmed = confirmed == true, Reset = reset == true }))
            .AllowAnonymous();

        pages.MapPost(PageLinks.Login, Login).AllowAnonymous().RequireRateLimiting(AttemptLimits.SignIn);

        // A sign-in with a passkey: its options, then what the device signed — the same limit as the sign-in.
        pages.MapPost(PageLinks.PasskeyRequestOptions, async (IAccountPasskeys passkeys, CancellationToken ct) =>
                TypedResults.Content(await passkeys.MakeRequestOptionsAsync(ct), "application/json"))
            .AllowAnonymous()
            .RequireRateLimiting(AttemptLimits.SignIn);
        pages.MapPost(PageLinks.PasskeySignIn, PasskeySignIn).AllowAnonymous().RequireRateLimiting(AttemptLimits.SignIn);

        return app;
    }

    private static async Task<IResult> PasskeySignIn(
        [FromForm] string? credentialJson,
        [FromForm] string? returnUrl,
        IAccountPasskeys passkeys,
        UserManager<IdentityUser<Guid>> userManager,
        SignInManager<IdentityUser<Guid>> signIns,
        TimeProvider clock,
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

        await signIns.SignInWithClaimsAsync(user, isPersistent: false, SignInClaims.Of(SignInClaims.Passkey, clock.GetUtcNow()));

        return local is null ? Results.Redirect(options.Value.DefaultReturnUrl) : Results.LocalRedirect(local);
    }

    private static async Task<IResult> Login(
        [FromForm] string email,
        [FromForm] string password,
        [FromForm] string? returnUrl,
        HttpContext http,
        IAccountService accountService,
        UserManager<IdentityUser<Guid>> userManager,
        SignInManager<IdentityUser<Guid>> signIns,
        TimeProvider clock,
        IOptions<AuthOptions> options,
        CancellationToken ct)
    {
        var local = ReturnUrls.Local(returnUrl);

        var result = await accountService.ValidateLoginAsync(email, password, ClientNetworks.OfRequest(http), ct);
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

        // Identity's own principal carries the account's security stamp, which the cookie is checked against at every use,
        // and how and when the sign-in was made.
        await signIns.SignInWithClaimsAsync(user, isPersistent: false, SignInClaims.Of(SignInClaims.Password, clock.GetUtcNow()));

        return local is null ? Results.Redirect(options.Value.DefaultReturnUrl) : Results.LocalRedirect(local);
    }

    private static RazorComponentResult Failed(string? returnUrl, string email, string error, bool offerResend) =>
        new RazorComponentResult<LoginPage>(new { ReturnUrl = returnUrl, Email = email, Error = error, OfferResend = offerResend })
        {
            StatusCode = StatusCodes.Status400BadRequest
        };
}
