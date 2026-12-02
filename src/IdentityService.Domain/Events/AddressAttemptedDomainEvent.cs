using Platform.Shared.Kernel.Domain;
using TurnBasedGame.IdentityService.Domain.Entities;

namespace TurnBasedGame.IdentityService.Domain.Events;

/// <summary>
/// Raised when someone tried to take the account's address — <see cref="Attempt"/>. Mapped to the
/// <c>identity-service.address-attempt-notice-requested</c> integration event, which this service's consumer turns into the
/// email telling the account so, at its address <see cref="Email"/>.
/// </summary>
public sealed record AddressAttemptedDomainEvent(Guid AccountId, string Email, AddressAttempt Attempt) : IDomainEvent;
