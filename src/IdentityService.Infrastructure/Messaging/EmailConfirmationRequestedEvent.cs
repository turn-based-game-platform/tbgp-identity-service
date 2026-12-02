using Platform.Shared.Contracts;

namespace TurnBasedGame.IdentityService.Infrastructure.Messaging;

/// <summary>
/// Integration event requesting an email confirmation message. Consumed only by this service, so it lives here, not in
/// the product's contracts.
/// Topic: identity-service.email-confirmation-requested
/// </summary>
public sealed record EmailConfirmationRequestedEvent : IntegrationEvent
{
    public Guid UserId { get; init; }
    public string Email { get; init; } = string.Empty;
    public string Token { get; init; } = string.Empty;

    /// <summary>Where confirming leads back to — a local path on this service (the app's sign-in), if any.</summary>
    public string? ReturnUrl { get; init; }
}
