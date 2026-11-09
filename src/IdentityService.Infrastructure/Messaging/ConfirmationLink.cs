namespace TurnBasedGame.IdentityService.Infrastructure.Messaging;

/// <summary>
/// The link a confirmation email carries: this service's confirmation page (<c>GET /confirm-email</c>), with
/// the return address when the registration had one, so confirming leads on to the app's sign-in.
/// </summary>
public static class ConfirmationLink
{
    public static string For(string baseUrl, EmailConfirmationRequestedEvent message)
    {
        var link = $"{baseUrl.TrimEnd('/')}/confirm-email?userId={message.UserId}&token={Uri.EscapeDataString(message.Token)}";
        return string.IsNullOrEmpty(message.ReturnUrl)
            ? link
            : $"{link}&returnUrl={Uri.EscapeDataString(message.ReturnUrl)}";
    }
}
