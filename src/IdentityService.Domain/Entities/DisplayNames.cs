using System.Text.RegularExpressions;

namespace TurnBasedGame.IdentityService.Domain.Entities;

/// <summary>
/// The rule of a player's display name: Latin letters, digits, <c>_</c>, <c>-</c> and <c>.</c> only — a mixed alphabet
/// is a forgery (a Cyrillic letter shaped like a Latin "a" makes a fake "admin") — and one name whatever its case
/// (<see cref="Normalize"/>), so "Alice" and "alice" cannot both exist.
/// </summary>
public static partial class DisplayNames
{
    /// <summary>The shortest name: a search starts at three characters, so a shorter name could not be found by it.</summary>
    public const int MinLength = 3;

    public const int MaxLength = 50;

    /// <summary>The characters a display name may hold (<c>\z</c>: <c>$</c> would also accept a trailing newline).</summary>
    public const string Pattern = @"^[A-Za-z0-9_.\-]+\z";

    /// <summary>Whether the characters of <paramref name="displayName"/> are the allowed ones (any length).</summary>
    public static bool HasAllowedCharacters(string displayName) => AllowedCharacters().IsMatch(displayName);

    /// <summary>Whether <paramref name="displayName"/> is a valid name: of an allowed length, allowed characters only.</summary>
    public static bool IsValid(string? displayName) =>
        displayName is { Length: >= MinLength and <= MaxLength } && HasAllowedCharacters(displayName);

    /// <summary>
    /// The form that makes a name unique and orders the lists: names that differ only in case are one name. The
    /// allowed characters are ASCII, so the invariant upper case is exact.
    /// </summary>
    public static string Normalize(string displayName) => displayName.ToUpperInvariant();

    [GeneratedRegex(Pattern)]
    private static partial Regex AllowedCharacters();
}
