namespace TurnBasedGame.IdentityService.Infrastructure.Auth;

/// <summary>
/// The certificate the Data Protection keys are encrypted under in the database (<see cref="KeyRing"/>) — the
/// deployment's environment, a secret.
/// </summary>
public sealed class KeyRingOptions
{
    public const string SectionName = "DataProtection";

    /// <summary>The certificate, in PEM; its public key encrypts each new key of the ring.</summary>
    public string Certificate { get; set; } = string.Empty;

    /// <summary>The certificate's RSA private key, in PEM; it decrypts the keys of the ring.</summary>
    public string CertificateKey { get; set; } = string.Empty;
}
