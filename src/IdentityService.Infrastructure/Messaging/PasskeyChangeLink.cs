namespace TurnBasedGame.IdentityService.Infrastructure.Messaging;

/// <summary>
/// The links of the emails that change an account's passkeys: this service's page that adds a key
/// (<c>GET /account/security/passkeys/add</c>) and the one that removes it (<c>GET /account/security/passkeys/remove</c>).
/// They work where the account is signed in here — the account is not in the link.
/// </summary>
public static class PasskeyChangeLink
{
    public static string ToAdd(string baseUrl, PasskeyAdditionRequestedEvent message) =>
        $"{baseUrl.TrimEnd('/')}/account/security/passkeys/add?token={Uri.EscapeDataString(message.Token)}";

    public static string ToRemove(string baseUrl, PasskeyRemovalRequestedEvent message) =>
        $"{baseUrl.TrimEnd('/')}/account/security/passkeys/remove?id={Uri.EscapeDataString(message.PasskeyId)}&token={Uri.EscapeDataString(message.Token)}";
}
