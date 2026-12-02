using MassTransit;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TurnBasedGame.IdentityService.Application.Abstractions;
using TurnBasedGame.IdentityService.Application.Auth;
using TurnBasedGame.IdentityService.Infrastructure.Logging;

namespace TurnBasedGame.IdentityService.Infrastructure.Messaging;

/// <summary>
/// Consumes <c>identity-service.email-change-requested</c> and sends the email to the new address via
/// <see cref="IEmailSender"/> — through the outbox, so a slow or failing email provider never holds the request; a failed
/// send is retried on the bus's ladder.
/// </summary>
public sealed class EmailChangeRequestedConsumer(
    IEmailSender emailSender,
    IOptions<AuthOptions> auth,
    ILogger<EmailChangeRequestedConsumer> logger) : IConsumer<EmailChangeRequestedEvent>
{
    public async Task Consume(ConsumeContext<EmailChangeRequestedEvent> context)
    {
        var msg = context.Message;

        // The link opens this service's page at its public address.
        await emailSender.SendEmailChangeAsync(msg.Email, EmailChangeLink.For(auth.Value.PublicAddress, msg), context.CancellationToken);

        IdentityLog.EmailChangeEmailSent(logger, msg.UserId);
    }
}
