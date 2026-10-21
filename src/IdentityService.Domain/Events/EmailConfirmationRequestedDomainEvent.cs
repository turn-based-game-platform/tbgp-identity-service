using Platform.Shared.Kernel.Domain;

namespace TurnBasedGame.IdentityService.Domain.Events;

/// <summary>
/// Raised when a player registers and needs an email confirmation message.
/// Mapped to the <c>identity-service.email-confirmation-requested</c> integration
/// event by the infrastructure mapper. Delivery is decoupled from registration:
/// the event is published via the transactional outbox and handled by a consumer
/// in this same service, so a slow/failing email provider never blocks registration.
/// </summary>
public sealed record EmailConfirmationRequestedDomainEvent(
    Guid UserId,
    string Email,
    string Token) : IDomainEvent;
