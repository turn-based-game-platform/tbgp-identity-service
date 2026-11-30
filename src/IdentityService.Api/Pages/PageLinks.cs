namespace TurnBasedGame.IdentityService.Api.Pages;

/// <summary>
/// The addresses of this service's pages, each carrying the return address on (escaped) when there is one.
/// </summary>
public static class PageLinks
{
    public const string Login = "/login";
    public const string Register = "/register";
    public const string RegisterSent = "/register/sent";
    public const string ConfirmEmail = "/confirm-email";
    public const string ResendConfirmation = "/resend-confirmation";

    /// <summary>The account pages' script, a static file of this service (<c>wwwroot</c>).</summary>
    public const string AccountScript = "/account.js";

    public static string ToLogin(string? returnUrl, bool confirmed = false) =>
        With(Login, ("confirmed", confirmed ? "true" : null), ("returnUrl", returnUrl));

    public static string ToRegister(string? returnUrl) => With(Register, ("returnUrl", returnUrl));

    public static string ToRegisterSent(string? returnUrl, bool resent = false) =>
        With(RegisterSent, ("resent", resent ? "true" : null), ("returnUrl", returnUrl));

    private static string With(string path, params (string Name, string? Value)[] query)
    {
        var parameters = string.Join('&', query
            .Where(p => p.Value is not null)
            .Select(p => $"{p.Name}={Uri.EscapeDataString(p.Value!)}"));
        return parameters.Length == 0 ? path : $"{path}?{parameters}";
    }
}
