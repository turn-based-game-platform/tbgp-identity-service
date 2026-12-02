using Platform.Shared.Kernel.Domain;

namespace TurnBasedGame.IdentityService.Domain.Events;

/// <summary>
/// Raised when the link that changes an account's e-mail address to <paramref name="NewEmail"/> is asked for. Mapped to the
/// <c>identity-service.email-change-requested</c> integration event, which this service's consumer turns into the email to
/// that address (through the outbox: a slow or failing email provider never holds the request).
/// </summary>
public sealed record EmailChangeRequestedDomainEvent(Guid AccountId, string NewEmail, string Token) : IDomainEvent;
