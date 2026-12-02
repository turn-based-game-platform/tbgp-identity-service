namespace TurnBasedGame.IdentityService.Infrastructure.Messaging;

/// <summary>
/// The links of the password reset's emails: this service's reset page (<c>GET /reset-password</c>), with the return
/// address when the request had one, so the reset leads on to the app's sign-in; and its "forgot your password" page, where
/// an account whose password someone else reset starts again.
/// </summary>
public static class ResetLink
{
    public static string For(string baseUrl, PasswordResetRequestedEvent message)
    {
        var link = $"{baseUrl.TrimEnd('/')}/reset-password?userId={message.UserId}&token={Uri.EscapeDataString(message.Token)}";
        return string.IsNullOrEmpty(message.ReturnUrl)
            ? link
            : $"{link}&returnUrl={Uri.EscapeDataString(message.ReturnUrl)}";
    }

    public static string ToForgotPassword(string baseUrl) => $"{baseUrl.TrimEnd('/')}/forgot-password";
}
