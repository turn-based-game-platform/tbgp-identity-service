using Platform.Shared.Kernel.Domain;

namespace TurnBasedGame.IdentityService.Domain.Events;

/// <summary>
/// Raised when a confirmation email is asked for an account — at registration and on a resend. Mapped to the
/// <c>identity-service.email-confirmation-requested</c> integration event, which this service's consumer turns into the
/// email (through the outbox: a slow or failing email provider never holds the request). <paramref name="ReturnUrl"/> is
/// where the player was headed (a local path on this service — the app's sign-in), carried through the link.
/// </summary>
public sealed record EmailConfirmationRequestedDomainEvent(
    Guid AccountId,
    string Email,
    string Token,
    string? ReturnUrl) : IDomainEvent;
