using Platform.Shared.Contracts;

namespace TurnBasedGame.IdentityService.Infrastructure.Messaging;

/// <summary>
/// Integration event requesting the email whose link removes the account's passkey <see cref="PasskeyId"/>. Consumed only
/// by this service.
/// Topic: identity-service.passkey-removal-requested
/// </summary>
public sealed record PasskeyRemovalRequestedEvent : IntegrationEvent
{
    public Guid UserId { get; init; }
    public string Email { get; init; } = string.Empty;

    /// <summary>The key to remove — its credential id in base64url.</summary>
    public string PasskeyId { get; init; } = string.Empty;

    public string Token { get; init; } = string.Empty;
}
