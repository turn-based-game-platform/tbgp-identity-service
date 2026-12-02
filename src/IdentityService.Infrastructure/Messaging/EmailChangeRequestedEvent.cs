using Platform.Shared.Contracts;

namespace TurnBasedGame.IdentityService.Infrastructure.Messaging;

/// <summary>
/// Integration event requesting the email to a new address of an account, carrying the link that makes it the account's.
/// Consumed only by this service, so it lives here rather than in the product's contracts.
/// Topic: identity-service.email-change-requested
/// </summary>
public sealed record EmailChangeRequestedEvent : IntegrationEvent
{
    public Guid UserId { get; init; }

    /// <summary>The new address — the email goes to it, and the link names it.</summary>
    public string Email { get; init; } = string.Empty;

    public string Token { get; init; } = string.Empty;
}
