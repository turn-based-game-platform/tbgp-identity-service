using Platform.Shared.Kernel.Domain;

namespace TurnBasedGame.IdentityService.Domain.Events;

/// <summary>
/// Raised when an account's password was reset by an emailed link. Mapped to the
/// <c>identity-service.password-reset-notice-requested</c> integration event, which this service's consumer turns into the
/// email telling the account so — to its address, where a stranger who reset it would be seen.
/// </summary>
public sealed record PasswordResetDomainEvent(Guid AccountId, string Email) : IDomainEvent;
