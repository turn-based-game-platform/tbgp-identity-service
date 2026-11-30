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

    /// <summary>The page of one's own password, for the person signed in here.</summary>
    public const string ChangePassword = "/account/password";

    /// <summary>The page of one's own e-mail address, for the person signed in here.</summary>
    public const string ChangeEmail = "/account/email";

    /// <summary>The page the emailed link to a new address opens, for the person signed in here with that account.</summary>
    public const string ConfirmEmailChange = "/account/email/confirm";

    public const string ForgotPassword = "/forgot-password";
    public const string ForgotPasswordSent = "/forgot-password/sent";

    /// <summary>The page an emailed reset link opens.</summary>
    public const string ResetPassword = "/reset-password";

    /// <summary>The account pages' script, a static file of this service (<c>wwwroot</c>).</summary>
    public const string AccountScript = "/account.js";

    /// <summary>The query parameter of the return address — the sign-in cookie's challenge writes it too.</summary>
    public const string ReturnUrlParameter = "returnUrl";

    public static string ToLogin(string? returnUrl, bool confirmed = false, bool reset = false) =>
        With(Login, ("confirmed", confirmed ? "true" : null), ("reset", reset ? "true" : null), (ReturnUrlParameter, returnUrl));

    public static string ToForgotPassword(string? returnUrl) => With(ForgotPassword, (ReturnUrlParameter, returnUrl));

    public static string ToForgotPasswordSent(string? returnUrl) => With(ForgotPasswordSent, (ReturnUrlParameter, returnUrl));

    public static string ToRegister(string? returnUrl) => With(Register, (ReturnUrlParameter, returnUrl));

    public static string ToRegisterSent(string? returnUrl, bool resent = false) =>
        With(RegisterSent, ("resent", resent ? "true" : null), (ReturnUrlParameter, returnUrl));

    public static string ToChangePassword(bool changed = false) => With(ChangePassword, ("changed", changed ? "true" : null));

    public static string ToChangeEmail(bool sent = false, bool changed = false) =>
        With(ChangeEmail, ("sent", sent ? "true" : null), ("changed", changed ? "true" : null));

    private static string With(string path, params (string Name, string? Value)[] query)
    {
        var parameters = string.Join('&', query
            .Where(p => p.Value is not null)
            .Select(p => $"{p.Name}={Uri.EscapeDataString(p.Value!)}"));
        return parameters.Length == 0 ? path : $"{path}?{parameters}";
    }
}
