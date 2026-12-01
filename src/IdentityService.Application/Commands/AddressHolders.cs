using TurnBasedGame.IdentityService.Application.Abstractions;
using TurnBasedGame.IdentityService.Domain.Entities;
using TurnBasedGame.IdentityService.Domain.Repositories;

namespace TurnBasedGame.IdentityService.Application.Commands;

/// <summary>
/// The account holding an address someone else tried to take — by registering with it, or by asking to change their own
/// address to it. The one who tried is answered as for a free address; the holder is told, in the same transaction.
/// </summary>
internal static class AddressHolders
{
    /// <summary>
    /// Tells <paramref name="holder"/> that someone tried its address (<see cref="PlayerProfile.AddressAttempted"/>) — if it
    /// is an account a password reset serves, with a player (a closed one has none here) and not banned: the email's advice
    /// is to sign in or set a new password.
    /// </summary>
    public static async Task TellOfAnAttemptAsync(
        this IPlayerProfileRepository profiles,
        RegisteredAccount holder,
        AddressAttempt attempt,
        TimeSpan cooldown,
        DateTime nowUtc,
        CancellationToken ct)
    {
        if (await profiles.GetByIdAsync(holder.UserId, ct) is { IsBanned: false } profile)
        {
            profile.AddressAttempted(attempt, holder.Email, cooldown, nowUtc);
        }
    }
}
