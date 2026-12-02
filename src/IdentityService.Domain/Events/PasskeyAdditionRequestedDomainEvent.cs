using Platform.Shared.Kernel.Domain;

namespace TurnBasedGame.IdentityService.Domain.Events;

/// <summary>
/// Raised when an account asks to add a passkey. Mapped to the <c>identity-service.passkey-addition-requested</c>
/// integration event, which this service's consumer turns into the email to the account's address carrying the link whose
/// page makes the key.
/// </summary>
public sealed record PasskeyAdditionRequestedDomainEvent(Guid AccountId, string Email, string Token) : IDomainEvent;
