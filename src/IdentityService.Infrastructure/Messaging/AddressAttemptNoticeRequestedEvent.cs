using Platform.Shared.Contracts;
using TurnBasedGame.IdentityService.Domain.Entities;

namespace TurnBasedGame.IdentityService.Infrastructure.Messaging;

/// <summary>
/// Integration event requesting the email that tells an account someone tried to take its address. Consumed only by this
/// service.
/// Topic: identity-service.address-attempt-notice-requested
/// </summary>
public sealed record AddressAttemptNoticeRequestedEvent : IntegrationEvent
{
    public Guid UserId { get; init; }

    /// <summary>The account's address, as it registered it — the email goes to it.</summary>
    public string Email { get; init; } = string.Empty;

    public AddressAttempt Attempt { get; init; }
}
