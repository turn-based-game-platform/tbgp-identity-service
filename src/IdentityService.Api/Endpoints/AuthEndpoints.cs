using System.Security.Claims;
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
/// Login/logout endpoints for the Identity Service's own cookie session. The BFF
/// redirects the browser here for the Authorization Code flow; after a successful
/// login the browser is redirected back to the authorize endpoint (via returnUrl).
/// </summary>
public static class AuthEndpoints
{
    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet(PageLinks.Login, (string? returnUrl, bool? confirmed) =>
            new RazorComponentResult<LoginPage>(new { ReturnUrl = ReturnUrls.Local(returnUrl), Confirmed = confirmed == true }))
            .AllowAnonymous();

        app.MapPost(PageLinks.Login, Login).AllowAnonymous().RequireRateLimiting(AttemptLimits.SignIn);
        // Passed as a Delegate: a method taking only HttpContext would otherwise bind to the RequestDelegate
        // overload, which discards the returned IResult — the redirect would never be sent (ASP0016).
        app.MapPost("/logout", (Delegate)Logout).AllowAnonymous();

        return app;
    }

    private static async Task<IResult> Login(
        [FromForm] string email,
        [FromForm] string password,
        [FromForm] string? returnUrl,
        HttpContext httpContext,
        IAccountService accountService,
        UserManager<IdentityUser<Guid>> userManager,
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

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.Name, user.UserName ?? user.Email ?? user.Id.ToString()),
            new(ClaimTypes.Email, user.Email ?? string.Empty)
        };

        var identity = new ClaimsIdentity(claims, IdentityConstants.ApplicationScheme);
        var principal = new ClaimsPrincipal(identity);
        await httpContext.SignInAsync(
            IdentityConstants.ApplicationScheme,
            principal,
            new AuthenticationProperties { IsPersistent = false });

        return local is null ? Results.Redirect(options.Value.DefaultReturnUrl) : Results.LocalRedirect(local);
    }

    private static RazorComponentResult Failed(string? returnUrl, string email, string error, bool offerResend) =>
        new RazorComponentResult<LoginPage>(new { ReturnUrl = returnUrl, Email = email, Error = error, OfferResend = offerResend })
        {
            StatusCode = StatusCodes.Status400BadRequest
        };

    private static async Task<IResult> Logout(HttpContext httpContext)
    {
        await httpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
        return Results.Redirect(PageLinks.Login);
    }
}
