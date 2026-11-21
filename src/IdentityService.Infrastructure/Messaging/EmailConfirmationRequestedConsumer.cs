using MassTransit;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TurnBasedGame.IdentityService.Application.Abstractions;
using TurnBasedGame.IdentityService.Application.Auth;
using TurnBasedGame.IdentityService.Infrastructure.Logging;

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
    IOptions<AuthOptions> auth,
    ILogger<EmailConfirmationRequestedConsumer> logger) : IConsumer<EmailConfirmationRequestedEvent>
{
    public async Task Consume(ConsumeContext<EmailConfirmationRequestedEvent> context)
    {
        var msg = context.Message;

        // The link opens this service's confirmation page at its public address, the one its tokens name as their issuer.
        var confirmationUrl = ConfirmationLink.For(auth.Value.PublicAddress, msg);

        await emailSender.SendConfirmationAsync(msg.Email, confirmationUrl, context.CancellationToken);

        IdentityLog.ConfirmationEmailSent(logger, msg.UserId);
    }
}
