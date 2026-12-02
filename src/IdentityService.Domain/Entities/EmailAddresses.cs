using System.Globalization;

namespace TurnBasedGame.IdentityService.Domain.Entities;

/// <summary>An account's e-mail address: how long it may be, and how it is shown where someone else could read it.</summary>
public static class EmailAddresses
{
    /// <summary>The longest address an account keeps — the account system's column.</summary>
    public const int MaxLength = 256;

    /// <summary>What stands for the hidden characters of a masked address.</summary>
    public const string Hidden = "•••";

    /// <summary>
    /// The address with its name hidden but for its first character — <c>n•••@example.com</c>: enough for its owner to
    /// know it, too little for anyone else to write to it; a name of one character is hidden whole. The domain stays.
    /// </summary>
    public static string Masked(string email)
    {
        var at = email.LastIndexOf('@');
        if (at < 0)
        {
            return Hidden;
        }

        var first = at > 0 ? StringInfo.GetNextTextElementLength(email) : 0;
        return first < at ? $"{email[..first]}{Hidden}{email[at..]}" : $"{Hidden}{email[at..]}";
    }
}
