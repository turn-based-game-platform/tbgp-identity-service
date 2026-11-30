using MassTransit;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TurnBasedGame.IdentityService.Application.Abstractions;
using TurnBasedGame.IdentityService.Application.Auth;
using TurnBasedGame.IdentityService.Infrastructure.Logging;

namespace TurnBasedGame.IdentityService.Infrastructure.Messaging;

/// <summary>
/// Consumes <c>identity-service.passkey-removal-requested</c> and sends the email whose link removes a passkey, via
/// <see cref="IEmailSender"/> — through the outbox; a failed send is retried on the bus's ladder.
/// </summary>
public sealed class PasskeyRemovalRequestedConsumer(
    IEmailSender emailSender,
    IOptions<AuthOptions> auth,
    ILogger<PasskeyRemovalRequestedConsumer> logger) : IConsumer<PasskeyRemovalRequestedEvent>
{
    public async Task Consume(ConsumeContext<PasskeyRemovalRequestedEvent> context)
    {
        var msg = context.Message;

        await emailSender.SendPasskeyRemovalAsync(msg.Email, PasskeyChangeLink.ToRemove(auth.Value.PublicAddress, msg), context.CancellationToken);

        IdentityLog.PasskeyChangeEmailSent(logger, msg.UserId);
    }
}
