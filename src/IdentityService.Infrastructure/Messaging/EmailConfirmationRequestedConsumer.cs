using MassTransit;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TurnBasedGame.IdentityService.Application.Abstractions;
using TurnBasedGame.IdentityService.Infrastructure.Services;

namespace TurnBasedGame.IdentityService.Infrastructure.Messaging;

/// <summary>
/// Consumes <c>identity-service.email-confirmation-requested</c> and sends the
/// confirmation email via <see cref="IEmailSender"/>. Delivery is decoupled from
/// registration: the event is published through the transactional outbox, so a slow or
/// failing email provider never blocks the register endpoint. Retries are handled by
/// MassTransit's redelivery policy, not by custom attempt counters.
/// </summary>
public sealed class EmailConfirmationRequestedConsumer(
    IEmailSender emailSender,
    IOptions<ResendOptions> options,
    ILogger<EmailConfirmationRequestedConsumer> logger) : IConsumer<EmailConfirmationRequestedEvent>
{
    public async Task Consume(ConsumeContext<EmailConfirmationRequestedEvent> context)
    {
        var msg = context.Message;

        // The link is built here (not in the domain) so this service's public address stays a configuration concern.
        var confirmationUrl = ConfirmationLink.For(options.Value.ConfirmationBaseUrl, msg);

        await emailSender.SendConfirmationAsync(msg.Email, confirmationUrl, context.CancellationToken);

        logger.LogInformation(
            "Email confirmation requested for {Email} (user {UserId})",
            msg.Email, msg.UserId);
    }
}
