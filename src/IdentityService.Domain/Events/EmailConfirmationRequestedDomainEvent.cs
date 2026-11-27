using Platform.Shared.Kernel.Domain;

namespace TurnBasedGame.IdentityService.Domain.Events;

/// <summary>
/// Raised when a player needs an email confirmation message — at registration and on a repeated request.
/// Mapped to the <c>identity-service.email-confirmation-requested</c> integration
/// event by the infrastructure mapper. Delivery is decoupled from registration:
/// the event is published via the transactional outbox and handled by a consumer
/// in this same service, so a slow/failing email provider never blocks registration.
/// <paramref name="ReturnUrl"/> is where the player was headed (a local path on this service — the app's sign-in),
/// carried through the link so confirming leads back there.
/// </summary>
public sealed record EmailConfirmationRequestedDomainEvent(
    Guid AccountId,
    string Email,
    string Token,
    string? ReturnUrl) : IDomainEvent;
