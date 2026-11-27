using System.Text;

namespace TurnBasedGame.IdentityService.Domain.Entities;

/// <summary>
/// The rule of a player's display name — an optional name of their own, shown on their profile beside the nickname:
/// any language and spaces, not unique. It is kept in one Unicode form (<see cref="Normalize"/>), so one name typed two
/// ways is stored and found as one, and it holds no character that is not text: no control character and no mark that
/// turns the direction of the text around (a name could otherwise show as another).
/// </summary>
public static class DisplayNames
{
    /// <summary>The longest display name, in UTF-16 units — the unit the clients count in.</summary>
    public const int MaxLength = 64;

    /// <summary>
    /// The name as it is kept: composed (NFC), its leading and trailing white space trimmed; null for none — an empty
    /// or blank name clears it.
    /// </summary>
    public static string? Normalize(string? displayName) =>
        string.IsNullOrWhiteSpace(displayName) ? null : displayName.Trim().Normalize(NormalizationForm.FormC);

    /// <summary>Whether <paramref name="displayName"/> (as <see cref="Normalize"/> keeps it) holds only text.</summary>
    public static bool HasAllowedCharacters(string displayName) =>
        !displayName.Any(c => char.IsControl(c) || IsDirectionMark(c));

    // The marks, embeddings, overrides and isolates of the Unicode bidirectional algorithm (ALM, LRM, RLM, LRE to RLO,
    // LRI to PDI).
    private static bool IsDirectionMark(char c) =>
        (int)c is 0x061C or 0x200E or 0x200F or (>= 0x202A and <= 0x202E) or (>= 0x2066 and <= 0x2069);
}
