using Platform.Shared.Kernel.Domain;

namespace TurnBasedGame.IdentityService.Domain.Events;

/// <summary>
/// Raised when a password reset link is asked for an account. Mapped to the
/// <c>identity-service.password-reset-requested</c> integration event, which this service's consumer turns into the email
/// (through the outbox: a slow or failing email provider never holds the request). <paramref name="ReturnUrl"/> is where
/// the player was headed (a local path on this service — the app's sign-in), carried through the link.
/// </summary>
public sealed record PasswordResetRequestedDomainEvent(
    Guid AccountId,
    string Email,
    string Token,
    string? ReturnUrl) : IDomainEvent;
