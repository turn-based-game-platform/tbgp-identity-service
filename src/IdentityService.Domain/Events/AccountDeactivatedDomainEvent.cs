using Platform.Shared.Kernel.Domain;

namespace TurnBasedGame.IdentityService.Domain.Events;

/// <summary>
/// Raised when an account is closed — by its owner or by an admin — named by the account's id. Mapped to the
/// <c>identity-service.account-deactivated</c> integration event, on which whatever the account is signed in with ends.
/// </summary>
public sealed record AccountDeactivatedDomainEvent(Guid AccountId) : IDomainEvent;
