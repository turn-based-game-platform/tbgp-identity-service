using MassTransit;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TurnBasedGame.IdentityService.Application.Abstractions;
using TurnBasedGame.IdentityService.Application.Auth;
using TurnBasedGame.IdentityService.Infrastructure.Logging;

namespace TurnBasedGame.IdentityService.Infrastructure.Messaging;

/// <summary>
/// Consumes <c>identity-service.passkey-addition-requested</c> and sends the email whose link adds a passkey, via
/// <see cref="IEmailSender"/> — through the outbox; a failed send is retried on the bus's ladder.
/// </summary>
public sealed class PasskeyAdditionRequestedConsumer(
    IEmailSender emailSender,
    IOptions<AuthOptions> auth,
    ILogger<PasskeyAdditionRequestedConsumer> logger) : IConsumer<PasskeyAdditionRequestedEvent>
{
    public async Task Consume(ConsumeContext<PasskeyAdditionRequestedEvent> context)
    {
        var msg = context.Message;

        await emailSender.SendPasskeyAdditionAsync(msg.Email, PasskeyChangeLink.ToAdd(auth.Value.PublicAddress, msg), context.CancellationToken);

        IdentityLog.PasskeyChangeEmailSent(logger, msg.UserId);
    }
}
