namespace TurnBasedGame.IdentityService.Domain.Entities;

/// <summary>Where a player's account stands (<see cref="PlayerProfile.Status"/>).</summary>
public enum PlayerStatus
{
    Active,
    Banned,
    Deactivated
}
