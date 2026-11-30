namespace TurnBasedGame.IdentityService.Application.Auth;

/// <summary>
/// What a link changing an account's passkeys carries out — the purpose its token is bound to: the request it belongs to
/// (<c>PlayerProfile.PasskeyChangeRequestId</c>), so a newer request or the change done kills it, and for a removal the key.
/// </summary>
public static class PasskeyChanges
{
    public static string AdditionPurpose(Guid requestId) => $"AddPasskey:{requestId}";

    public static string RemovalPurpose(Guid requestId, string passkeyId) => $"RemovePasskey:{passkeyId}:{requestId}";
}
