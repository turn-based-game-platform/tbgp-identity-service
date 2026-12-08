namespace TurnBasedGame.IdentityService.Domain.Entities;

/// <summary>
/// Where a player's account stands: <c>Active</c> — seen by other players; <c>Pending</c> — not activated yet, its e-mail
/// not confirmed (it never signed in); <c>Banned</c> — banned by an admin; <c>Deactivated</c> — closed by its owner or an
/// admin. A later one outranks an earlier one; only an active player is seen by other players.
/// </summary>
public enum PlayerStatus
{
    Active,
    Pending,
    Banned,
    Deactivated
}
