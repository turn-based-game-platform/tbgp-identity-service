using Platform.Shared.Kernel.Domain;

namespace TurnBasedGame.IdentityService.Domain.Events;

/// <summary>
/// Raised when an account asks to remove one of its passkeys (<paramref name="PasskeyId"/>, base64url). Mapped to the
/// <c>identity-service.passkey-removal-requested</c> integration event, which this service's consumer turns into the email
/// to the account's address carrying the link whose page removes the key.
/// </summary>
public sealed record PasskeyRemovalRequestedDomainEvent(Guid AccountId, string Email, string PasskeyId, string Token) : IDomainEvent;
