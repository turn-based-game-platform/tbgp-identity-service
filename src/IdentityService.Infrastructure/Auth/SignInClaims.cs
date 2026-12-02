using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using OpenIddict.Abstractions;

namespace TurnBasedGame.IdentityService.Infrastructure.Auth;

/// <summary>
/// How and when the person signed in here, as the sign-in cookie carries it: <c>amr</c> — <see cref="Password"/> or
/// <see cref="Passkey"/> (RFC 8176) — and <c>auth_time</c>, in seconds since the epoch. The sign-in sets them, and whatever
/// issues the cookie anew carries them over: the check of the security stamp at every use (which rebuilds the principal and
/// resets the cookie's issue time — so that time is no record of the sign-in) and the sign-in renewed after a change of
/// what the account signs in with. The authorization endpoint passes both into the tokens' principal; the identity token
/// carries them.
/// </summary>
public static class SignInClaims
{
    /// <summary>A sign-in with the password.</summary>
    public const string Password = "pwd";

    /// <summary>A sign-in with a passkey: proof of possession of its key.</summary>
    public const string Passkey = "pop";

    private const string MethodType = OpenIddictConstants.Claims.AuthenticationMethodReference;
    private const string TimeType = OpenIddictConstants.Claims.AuthenticationTime;

    /// <summary>The claims of a sign-in made now by <paramref name="method"/>.</summary>
    public static IReadOnlyList<Claim> Of(string method, DateTimeOffset signedInAt) =>
    [
        new(MethodType, method),
        new(TimeType, signedInAt.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture), ClaimValueTypes.Integer64)
    ];

    /// <summary>The method of the principal's sign-in, or null when it names none.</summary>
    public static string? MethodOf(ClaimsPrincipal principal) => principal.FindFirst(MethodType)?.Value;

    /// <summary>When the principal signed in, or null when it does not say.</summary>
    public static DateTimeOffset? TimeOf(ClaimsPrincipal principal) =>
        long.TryParse(principal.FindFirst(TimeType)?.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds)
            ? DateTimeOffset.FromUnixTimeSeconds(seconds)
            : null;

    /// <summary>Copies the sign-in's claims of <paramref name="from"/> to the principal issued in its place.</summary>
    public static void Carry(ClaimsPrincipal? from, ClaimsPrincipal? to) =>
        to?.Identities.First().AddClaims(CarriedBy(from));

    /// <summary>
    /// Issues the sign-in here anew for <paramref name="account"/> — after what it signs in with changed, under its new
    /// security stamp — keeping how and when it was made and its cookie's lifetime, as Identity's own refresh does with
    /// <c>amr</c> alone.
    /// </summary>
    public static async Task RenewSignInAsync(this SignInManager<IdentityUser<Guid>> signIns, IdentityUser<Guid> account)
    {
        var current = await signIns.Context.AuthenticateAsync(IdentityConstants.ApplicationScheme);
        await signIns.SignInWithClaimsAsync(account, current.Properties, CarriedBy(current.Principal));
    }

    private static List<Claim> CarriedBy(ClaimsPrincipal? principal) =>
        principal is null
            ? []
            : [.. principal.Claims
                .Where(claim => claim.Type is MethodType or TimeType)
                .Select(claim => new Claim(claim.Type, claim.Value, claim.ValueType))];
}
