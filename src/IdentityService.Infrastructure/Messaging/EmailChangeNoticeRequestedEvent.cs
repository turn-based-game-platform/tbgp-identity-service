using Platform.Shared.Contracts;

namespace TurnBasedGame.IdentityService.Infrastructure.Messaging;

/// <summary>
/// Integration event requesting the email that tells an account's previous address it was changed. Consumed only by this
/// service.
/// Topic: identity-service.email-change-notice-requested
/// </summary>
public sealed record EmailChangeNoticeRequestedEvent : IntegrationEvent
{
    public Guid UserId { get; init; }

    /// <summary>The previous address — the email goes to it.</summary>
    public string Email { get; init; } = string.Empty;

    /// <summary>The new address, masked: the previous one may no longer be its owner's to read.</summary>
    public string MaskedNewEmail { get; init; } = string.Empty;

    /// <summary>The change's own record of giving the previous address back — the link names it.</summary>
    public Guid RevertId { get; init; }

    /// <summary>The token of that link (the record keeps only its hash).</summary>
    public string RevertToken { get; init; } = string.Empty;
}
