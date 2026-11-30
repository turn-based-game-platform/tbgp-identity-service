using Platform.Shared.Contracts;

namespace TurnBasedGame.IdentityService.Infrastructure.Messaging;

/// <summary>
/// Integration event requesting the email that tells an account its password was reset. Consumed only by this service.
/// Topic: identity-service.password-reset-notice-requested
/// </summary>
public sealed record PasswordResetNoticeRequestedEvent : IntegrationEvent
{
    public Guid UserId { get; init; }
    public string Email { get; init; } = string.Empty;
}
