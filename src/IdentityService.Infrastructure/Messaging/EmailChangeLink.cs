namespace TurnBasedGame.IdentityService.Infrastructure.Messaging;

/// <summary>
/// The link the email to a new address carries: this service's page that confirms it (<c>GET /account/email/confirm</c>),
/// naming the address and the token. It works where the account is signed in here — the account is not in the link.
/// </summary>
public static class EmailChangeLink
{
    public static string For(string baseUrl, EmailChangeRequestedEvent message) =>
        $"{baseUrl.TrimEnd('/')}/account/email/confirm?email={Uri.EscapeDataString(message.Email)}&token={Uri.EscapeDataString(message.Token)}";
}
