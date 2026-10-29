namespace TurnBasedGame.IdentityService.Api.Pages;

/// <summary>
/// The one rule for the return address the pages carry (sign-in, registration, the confirmation link): only a
/// local path on this host is followed. An absolute, protocol-relative (<c>//host</c>, <c>/\host</c>) or
/// otherwise odd address is dropped — after our own sign-in page it could send the browser anywhere (open
/// redirect). The sign-in flow always returns to a local path: the authorization endpoint of this service.
/// </summary>
public static class ReturnUrls
{
    /// <summary>Longer than any authorization request this service builds; longer input is not followed.</summary>
    private const int MaxLength = 2048;

    /// <summary>The address when it is a local path, otherwise <c>null</c>.</summary>
    public static string? Local(string? returnUrl)
    {
        if (string.IsNullOrEmpty(returnUrl) || returnUrl.Length > MaxLength || returnUrl[0] != '/')
        {
            return null;
        }

        // "//host" and "/\host" are read by browsers as another host. A control character can turn into one of them
        // (browsers drop tabs and line breaks from a URL), so no control character is accepted at all.
        if (returnUrl.Length > 1 && returnUrl[1] is '/' or '\\')
        {
            return null;
        }

        return returnUrl.Any(char.IsControl) ? null : returnUrl;
    }
}
