using Platform.Shared.Contracts;

namespace TurnBasedGame.IdentityService.Infrastructure.Messaging;

/// <summary>
/// Integration event requesting a password reset email. Consumed only by this service, so it lives here rather than in
/// the product's contracts — it never crosses a service boundary.
/// Topic: identity-service.password-reset-requested
/// </summary>
public sealed record PasswordResetRequestedEvent : IntegrationEvent
{
    public Guid UserId { get; init; }
    public string Email { get; init; } = string.Empty;
    public string Token { get; init; } = string.Empty;

    /// <summary>Where the reset leads back to — a local path on this service (the app's sign-in), if any.</summary>
    public string? ReturnUrl { get; init; }
}
