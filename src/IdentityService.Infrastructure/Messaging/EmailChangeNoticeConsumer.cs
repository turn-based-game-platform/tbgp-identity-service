using MassTransit;
using Microsoft.Extensions.Logging;
using TurnBasedGame.IdentityService.Application.Abstractions;
using TurnBasedGame.IdentityService.Infrastructure.Logging;

namespace TurnBasedGame.IdentityService.Infrastructure.Messaging;

/// <summary>
/// Consumes <c>identity-service.email-change-notice-requested</c> and tells the account's previous address that it was
/// changed, via <see cref="IEmailSender"/>, naming the new one masked.
/// </summary>
public sealed class EmailChangeNoticeConsumer(
    IEmailSender emailSender,
    ILogger<EmailChangeNoticeConsumer> logger) : IConsumer<EmailChangeNoticeRequestedEvent>
{
    public async Task Consume(ConsumeContext<EmailChangeNoticeRequestedEvent> context)
    {
        var msg = context.Message;

        await emailSender.SendEmailChangeNoticeAsync(msg.Email, msg.MaskedNewEmail, context.CancellationToken);

        IdentityLog.EmailChangeNoticeSent(logger, msg.UserId);
    }
}
