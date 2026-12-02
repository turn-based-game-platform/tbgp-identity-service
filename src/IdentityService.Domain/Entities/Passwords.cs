namespace TurnBasedGame.IdentityService.Domain.Entities;

/// <summary>
/// The rule of an account's password: long enough, not obvious, and not the account's own name. A long password is what
/// makes it hard to guess; a rule of composition (a digit, a capital letter, a symbol) only makes it harder to remember,
/// so there is none. What a guesser tries first is refused: a password made mostly of runs — one character repeated, a
/// sequence of letters or digits, a stretch of a keyboard row, either way — or one that holds the nickname or the
/// e-mail address's name.
/// </summary>
public static class Passwords
{
    /// <summary>The shortest password: sixteen characters, a phrase of a few words.</summary>
    public const int MinLength = 16;

    /// <summary>The longest password the account pages take.</summary>
    public const int MaxLength = 100;

    /// <summary>The shortest run a guesser takes for granted: "aaa", "abc", "321", "qwe".</summary>
    public const int MinRunLength = 3;

    /// <summary>
    /// The fewest characters a password keeps once its runs are taken out — half the shortest password: below it the
    /// runs are the password.
    /// </summary>
    public const int MinCharactersBesideRuns = MinLength / 2;

    /// <summary>The shortest name a password may not hold: a shorter one is inside too many words to refuse.</summary>
    public const int MinNameLength = 4;

    // The keyboard's rows, unshifted and shifted, in the layouts the players type on (Latin and Cyrillic): a run along a
    // row is one key after another, whatever the letters.
    private static readonly string[] KeyboardRows =
    [
        "`1234567890-=", "~!@#$%^&*()_+", "qwertyuiop[]", "asdfghjkl;'", "zxcvbnm,./",
        "ё1234567890", "йцукенгшщзхъ", "фывапролджэ", "ячсмитьбю." // gitleaks:allow
    ];

    // What may follow a character in a run: itself; the next or the previous letter or digit; the key to its right or
    // to its left on a row.
    private static readonly Func<char, char, bool>[] Follows =
    [
        (previous, next) => next == previous,
        (previous, next) => next == previous + 1 && InOneSequence(previous, next),
        (previous, next) => next == previous - 1 && InOneSequence(previous, next),
        (previous, next) => KeyboardRows.Any(row => row.IndexOf(next) is > 0 and var at && row[at - 1] == previous),
        (previous, next) => KeyboardRows.Any(row => row.IndexOf(previous) is > 0 and var at && row[at - 1] == next)
    ];

    /// <summary>Whether <paramref name="password"/> is of an allowed length.</summary>
    public static bool IsValid(string? password) => password is { Length: >= MinLength and <= MaxLength };

    /// <summary>
    /// Whether <paramref name="password"/> is obvious: once every run of at least <see cref="MinRunLength"/> characters is
    /// taken out — one character repeated, a sequence of letters or digits, a stretch of a keyboard row, either way, whatever
    /// the case — fewer than <see cref="MinCharactersBesideRuns"/> characters are left.
    /// </summary>
    public static bool IsObvious(string password)
    {
        var text = password.ToLowerInvariant();
        var left = 0;
        for (var at = 0; at < text.Length;)
        {
            var run = Follows.Max(follows => RunLength(text, at, follows));
            if (run >= MinRunLength)
            {
                at += run;
            }
            else
            {
                left++;
                at++;
            }
        }

        return left < MinCharactersBesideRuns;
    }

    /// <summary>
    /// Whether <paramref name="password"/> holds the account's nickname or the name of its e-mail address (the part before
    /// <c>@</c>), whatever the case — each only when it is at least <see cref="MinNameLength"/> characters long.
    /// </summary>
    public static bool HoldsTheAccountsName(string password, string? email, string? nickname)
    {
        var name = email?.Split('@')[0];
        return new[] { nickname, name }.Any(part =>
            part is { Length: >= MinNameLength } && password.Contains(part, StringComparison.OrdinalIgnoreCase));
    }

    // Two characters of one sequence: both letters or both digits.
    private static bool InOneSequence(char previous, char next) =>
        (char.IsLetter(previous) && char.IsLetter(next)) || (char.IsDigit(previous) && char.IsDigit(next));

    private static int RunLength(string text, int start, Func<char, char, bool> follows)
    {
        var end = start + 1;
        while (end < text.Length && follows(text[end - 1], text[end]))
        {
            end++;
        }

        return end - start;
    }
}
