namespace TurnBasedGame.IdentityService.Domain.Entities;

/// <summary>
/// An account's passkeys — keys a device keeps, signing in without a password: how many an account keeps, and what its
/// owner names one.
/// </summary>
public static class Passkeys
{
    /// <summary>The most keys one account keeps — enough for every device of a person, a bound on the table's growth.</summary>
    public const int MaxPerAccount = 20;

    /// <summary>The longest name a person gives a key.</summary>
    public const int MaxNameLength = 64;

    /// <summary>The longest id of a key in base64url — WebAuthn's 1023 bytes, written so.</summary>
    public const int MaxIdLength = 1364;

    /// <summary>The name of a key its owner left unnamed.</summary>
    public const string DefaultName = "Passkey";

    /// <summary>The name as it is kept: trimmed, and <see cref="DefaultName"/> for a blank one.</summary>
    public static string Name(string? name) => string.IsNullOrWhiteSpace(name) ? DefaultName : name.Trim();
}
