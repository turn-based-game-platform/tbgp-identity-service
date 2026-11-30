using Platform.Shared.Kernel.Domain;

namespace TurnBasedGame.IdentityService.Domain.Events;

/// <summary>
/// Raised when an account no longer holds the admin's rights, named by the account's id. Mapped to the
/// <c>identity-service.admin-rights-revoked</c> integration event, on which whatever it is signed in with as an admin
/// ends.
/// </summary>
public sealed record AdminRightsRevokedDomainEvent(Guid AccountId) : IDomainEvent;
