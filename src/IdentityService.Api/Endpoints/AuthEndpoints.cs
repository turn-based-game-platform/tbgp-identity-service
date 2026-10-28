using System.Security.Claims;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using TurnBasedGame.IdentityService.Application.Abstractions;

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
        app.MapGet("/login", (string? returnUrl, HttpContext httpContext, IAntiforgery antiforgery) =>
        {
            var tokens = antiforgery.GetAndStoreTokens(httpContext);
            return Results.Content(
                LoginPageHtml(returnUrl ?? "/", tokens.RequestToken ?? string.Empty),
                "text/html");
        }).AllowAnonymous();

        app.MapPost("/login", Login).AllowAnonymous();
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
        UserManager<IdentityUser<Guid>> userManager)
    {
        var result = await accountService.ValidateLoginAsync(email, password);
        if (!result.IsSuccess)
        {
            return Results.Redirect($"/login?error=invalid&returnUrl={Uri.EscapeDataString(returnUrl ?? "/")}");
        }

        var user = await userManager.FindByIdAsync(result.Value.ToString());
        if (user is null)
        {
            return Results.Redirect($"/login?error=invalid&returnUrl={Uri.EscapeDataString(returnUrl ?? "/")}");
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

        return Results.Redirect(returnUrl ?? "/");
    }

    private static async Task<IResult> Logout(HttpContext httpContext)
    {
        await httpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
        return Results.Redirect("/login");
    }

    private static string LoginPageHtml(string returnUrl, string requestToken) => $$"""
        <!DOCTYPE html>
        <html>
        <head><title>Sign in</title></head>
        <body>
            <h1>Sign in</h1>
            <form method="post" action="/login">
                <input type="hidden" name="returnUrl" value="{{returnUrl}}" />
                <input type="hidden" name="__RequestVerificationToken" value="{{requestToken}}" />
                <div><label>Email <input type="email" name="email" required /></label></div>
                <div><label>Password <input type="password" name="password" required /></label></div>
                <button type="submit">Sign in</button>
            </form>
        </body>
        </html>
        """;
}
