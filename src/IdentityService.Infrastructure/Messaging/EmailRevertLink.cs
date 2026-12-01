namespace TurnBasedGame.IdentityService.Infrastructure.Messaging;

/// <summary>
/// The link of the e-mail change's notice that gives the previous address back: this service's page
/// (<c>GET /restore-email</c>, open without a sign-in), naming the change's record and carrying its token.
/// </summary>
public static class EmailRevertLink
{
    public static string For(string baseUrl, EmailChangeNoticeRequestedEvent message) =>
        $"{baseUrl.TrimEnd('/')}/restore-email?id={message.RevertId}&token={Uri.EscapeDataString(message.RevertToken)}";
}
