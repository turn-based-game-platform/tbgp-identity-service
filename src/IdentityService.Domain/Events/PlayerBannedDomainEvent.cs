using Platform.Shared.Kernel.Domain;

namespace TurnBasedGame.IdentityService.Domain.Events;

/// <summary>
/// Raised when an admin bans a player — named by the player's id, the account's: the one id the other services know.
/// Mapped to the <c>identity-service.user-banned</c> integration event by the infrastructure mapper.
/// </summary>
public sealed record PlayerBannedDomainEvent(
    Guid PlayerId,
    string Reason,
    Guid BannedByAdminId) : IDomainEvent;
