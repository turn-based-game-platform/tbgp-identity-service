using Platform.Shared.Contracts;
using TurnBasedGame.Contracts.IdentityService;
using Platform.Shared.Infrastructure.Persistence;
using Platform.Shared.Kernel.Domain;
using TurnBasedGame.IdentityService.Domain.Events;

namespace TurnBasedGame.IdentityService.Infrastructure.Messaging;

/// <summary>
/// Maps identity domain events to their integration event shapes.
/// The envelope (EventId, OccurredAtUtc, TraceId, CorrelationId) is filled by the
/// <see cref="DomainEventDispatcherInterceptor"/>, not here.
/// </summary>
public sealed class IdentityDomainEventMapper : IDomainEventMapper
{
    public IntegrationEvent? Map(IDomainEvent domainEvent) => domainEvent switch
    {
        PlayerBannedDomainEvent e => new UserBannedEvent
        {
            PlayerId = e.PlayerId,
            Reason = e.Reason,
            BannedByAdminId = e.BannedByAdminId
        },
        AccountDeactivatedDomainEvent e => new AccountDeactivatedEvent { AccountId = e.AccountId },
        AdminRightsRevokedDomainEvent e => new AdminRightsRevokedEvent { AccountId = e.AccountId },
        AccountCredentialsChangedDomainEvent e => new AccountCredentialsChangedEvent { AccountId = e.AccountId },
        EmailConfirmationRequestedDomainEvent e => new EmailConfirmationRequestedEvent
        {
            UserId = e.AccountId,
            Email = e.Email,
            Token = e.Token,
            ReturnUrl = e.ReturnUrl
        },
        PasswordResetRequestedDomainEvent e => new PasswordResetRequestedEvent
        {
            UserId = e.AccountId,
            Email = e.Email,
            Token = e.Token,
            ReturnUrl = e.ReturnUrl
        },
        PasswordResetDomainEvent e => new PasswordResetNoticeRequestedEvent { UserId = e.AccountId, Email = e.Email },
        EmailChangeRequestedDomainEvent e => new EmailChangeRequestedEvent { UserId = e.AccountId, Email = e.NewEmail, Token = e.Token },
        EmailChangedDomainEvent e => new EmailChangeNoticeRequestedEvent
        {
            UserId = e.AccountId,
            Email = e.PreviousEmail,
            MaskedNewEmail = e.MaskedNewEmail,
            RevertId = e.RevertId,
            RevertToken = e.RevertToken
        },
        AddressAttemptedDomainEvent e => new AddressAttemptNoticeRequestedEvent { UserId = e.AccountId, Email = e.Email, Attempt = e.Attempt },
        PasskeyAdditionRequestedDomainEvent e => new PasskeyAdditionRequestedEvent { UserId = e.AccountId, Email = e.Email, Token = e.Token },
        PasskeyRemovalRequestedDomainEvent e => new PasskeyRemovalRequestedEvent
        {
            UserId = e.AccountId,
            Email = e.Email,
            PasskeyId = e.PasskeyId,
            Token = e.Token
        },
        _ => null
    };
}
