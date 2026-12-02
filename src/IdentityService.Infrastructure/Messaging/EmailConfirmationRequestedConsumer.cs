using MassTransit;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TurnBasedGame.IdentityService.Application.Abstractions;
using TurnBasedGame.IdentityService.Application.Auth;
using TurnBasedGame.IdentityService.Infrastructure.Logging;

namespace TurnBasedGame.IdentityService.Infrastructure.Messaging;

/// <summary>
/// Consumes <c>identity-service.email-confirmation-requested</c> and sends the confirmation email via
/// <see cref="IEmailSender"/> — through the outbox, so a slow or failing email provider never holds the request; a failed
/// send is retried on the bus's ladder.
/// </summary>
public sealed class EmailConfirmationRequestedConsumer(
    IEmailSender emailSender,
    IOptions<AuthOptions> auth,
    ILogger<EmailConfirmationRequestedConsumer> logger) : IConsumer<EmailConfirmationRequestedEvent>
{
    public async Task Consume(ConsumeContext<EmailConfirmationRequestedEvent> context)
    {
        var msg = context.Message;

        var confirmationUrl = ConfirmationLink.For(auth.Value.PublicAddress, msg);

        await emailSender.SendConfirmationAsync(msg.Email, confirmationUrl, context.CancellationToken);

        IdentityLog.ConfirmationEmailSent(logger, msg.UserId);
    }
}
