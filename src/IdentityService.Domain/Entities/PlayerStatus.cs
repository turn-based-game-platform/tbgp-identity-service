namespace TurnBasedGame.IdentityService.Domain.Entities;

/// <summary>
/// Where a player's account stands (<see cref="PlayerProfile.Status"/>); a later one outranks an earlier one. Only an
/// active player is seen by other players.
/// </summary>
public enum PlayerStatus
{
    Active,

    /// <summary>Not activated yet: the account's e-mail is not confirmed (it never signed in).</summary>
    Pending,

    Banned,
    Deactivated
}
