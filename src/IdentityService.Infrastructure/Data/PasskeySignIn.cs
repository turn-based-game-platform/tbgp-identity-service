namespace TurnBasedGame.IdentityService.Infrastructure.Data;

/// <summary>
/// When a passkey last signed its account in here — what Identity does not keep of a key. One row per key, gone with the
/// key (the database holds it to the key and cascades its removal).
/// </summary>
public sealed class PasskeySignIn
{
    public byte[] CredentialId { get; set; } = [];

    public DateTime LastAtUtc { get; set; }
}
