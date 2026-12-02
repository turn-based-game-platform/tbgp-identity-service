using Platform.Shared.Contracts;

namespace TurnBasedGame.IdentityService.Infrastructure.Messaging;

/// <summary>
/// Integration event requesting the email whose link adds a passkey to the account. Consumed only by this service.
/// Topic: identity-service.passkey-addition-requested
/// </summary>
public sealed record PasskeyAdditionRequestedEvent : IntegrationEvent
{
    public Guid UserId { get; init; }
    public string Email { get; init; } = string.Empty;
    public string Token { get; init; } = string.Empty;
}
