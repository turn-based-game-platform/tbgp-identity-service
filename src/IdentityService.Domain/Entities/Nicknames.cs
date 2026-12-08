using System.Collections.Frozen;
using System.Text.RegularExpressions;

namespace TurnBasedGame.IdentityService.Domain.Entities;

/// <summary>
/// The rule of a player's nickname — the @-name every other player knows them by: Latin letters, digits, <c>_</c>,
/// <c>-</c> and <c>.</c> only — a mixed alphabet is a forgery (a Cyrillic letter shaped like a Latin "a" makes a fake
/// "admin") — and one nickname whatever its case (<see cref="Normalize"/>), so "Alice" and "alice" cannot both exist.
/// </summary>
public static partial class Nicknames
{
    /// <summary>The shortest nickname: a search starts at three characters, so a shorter one could not be found by it.</summary>
    public const int MinLength = 3;

    public const int MaxLength = 50;

    /// <summary>The characters a nickname may hold (<c>\z</c>: <c>$</c> would also accept a trailing newline).</summary>
    public const string Pattern = "^" + AllowedCharacterClass + @"+\z";

    /// <summary>
    /// <see cref="Pattern"/> as a client's schema states it (ECMA-262, which knows no <c>\z</c> and whose <c>$</c> ends the
    /// text).
    /// </summary>
    public const string PortablePattern = "^" + AllowedCharacterClass + "+$";

    private const string AllowedCharacterClass = @"[A-Za-z0-9_.\-]";

    /// <summary>Whether the characters of <paramref name="nickname"/> are the allowed ones (any length).</summary>
    public static bool HasAllowedCharacters(string nickname) => AllowedCharacters().IsMatch(nickname);

    /// <summary>Whether <paramref name="nickname"/> is a valid one: of an allowed length, allowed characters only.</summary>
    public static bool IsValid(string? nickname) =>
        nickname is { Length: >= MinLength and <= MaxLength } && HasAllowedCharacters(nickname);

    /// <summary>
    /// The form that makes a nickname unique and orders the lists: nicknames that differ only in case are one. The
    /// allowed characters are ASCII, so the invariant upper case is exact.
    /// </summary>
    public static string Normalize(string nickname) => nickname.ToUpperInvariant();

    /// <summary>
    /// Whether <paramref name="nickname"/>, whatever its case, is kept for the platform: a player named so would pass for
    /// the platform's own. A player's request is held to it; the owner's seed is not — the owner is the platform's.
    /// </summary>
    public static bool IsReserved(string nickname) => Reserved.Contains(Normalize(nickname));

    private static readonly FrozenSet<string> Reserved = new[]
    {
        "admin", "administrator", "moderator", "support", "system", "owner", "root", "staff", "official"
    }.Select(Normalize).ToFrozenSet(StringComparer.Ordinal);

    [GeneratedRegex(Pattern)]
    private static partial Regex AllowedCharacters();
}
