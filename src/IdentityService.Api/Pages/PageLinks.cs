namespace TurnBasedGame.IdentityService.Api.Pages;

/// <summary>
/// The addresses of this service's pages, each carrying the return address on (escaped) when there is one.
/// </summary>
public static class PageLinks
{
    public const string Login = "/login";

    /// <summary>The sign-in with a passkey (a form of the sign-in page).</summary>
    public const string PasskeySignIn = "/login/passkey";

    /// <summary>The options of a passkey's sign-in, for the sign-in page's script.</summary>
    public const string PasskeyRequestOptions = "/login/passkey/request-options";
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

    /// <summary>The page of one's own passkeys, for the person signed in here.</summary>
    public const string AccountSecurity = "/account/security";

    /// <summary>Asks for the link that adds a passkey (a form of the security page).</summary>
    public const string AskToAddPasskey = "/account/security/passkeys/ask-to-add";

    /// <summary>Asks for the link that removes a passkey (a form of the security page).</summary>
    public const string AskToRemovePasskey = "/account/security/passkeys/ask-to-remove";

    /// <summary>The page the emailed link to add a passkey opens: the key is made there.</summary>
    public const string AddPasskey = "/account/security/passkeys/add";

    /// <summary>The options of a new key, for the add page's script.</summary>
    public const string PasskeyCreationOptions = "/account/security/passkeys/creation-options";

    /// <summary>The page the emailed link to remove a passkey opens.</summary>
    public const string RemovePasskey = "/account/security/passkeys/remove";

    public const string ForgotPassword = "/forgot-password";
    public const string ForgotPasswordSent = "/forgot-password/sent";

    /// <summary>The page an emailed reset link opens.</summary>
    public const string ResetPassword = "/reset-password";

    /// <summary>The link of an e-mail change's notice that gives the previous address back.</summary>
    public const string EmailRevert = "/restore-email";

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

    /// <summary>The security page, telling what just happened (<see cref="SecurityNotice"/>), if anything.</summary>
    public static string ToAccountSecurity(SecurityNotice? notice = null) =>
        With(AccountSecurity, ("notice", notice?.ToString()));

    private static string With(string path, params (string Name, string? Value)[] query)
    {
        var parameters = string.Join('&', query
            .Where(p => p.Value is not null)
            .Select(p => $"{p.Name}={Uri.EscapeDataString(p.Value!)}"));
        return parameters.Length == 0 ? path : $"{path}?{parameters}";
    }
}
