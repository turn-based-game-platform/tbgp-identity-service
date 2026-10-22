using Platform.Shared.Contracts;

namespace TurnBasedGame.IdentityService.Infrastructure.Messaging;

/// <summary>
/// Integration event requesting an email confirmation message. Consumed only by this
/// service (self-consumed via RabbitMQ), so it lives here rather than in
/// <c>Platform.Shared.Contracts</c> — it never crosses a service boundary.
/// Topic: identity-service.email-confirmation-requested
/// </summary>
public sealed record EmailConfirmationRequestedEvent : IntegrationEvent
{
    public Guid UserId { get; init; }
    public string Email { get; init; } = string.Empty;
    public string Token { get; init; } = string.Empty;
}
