using MassTransit;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TurnBasedGame.IdentityService.Application.Abstractions;
using TurnBasedGame.IdentityService.Application.Auth;
using TurnBasedGame.IdentityService.Infrastructure.Logging;

namespace TurnBasedGame.IdentityService.Infrastructure.Messaging;

/// <summary>
/// Consumes <c>identity-service.password-reset-requested</c> and sends the password reset email via
/// <see cref="IEmailSender"/> — through the outbox, so a slow or failing email provider never holds the request; a failed
/// send is retried on the bus's ladder.
/// </summary>
public sealed class PasswordResetRequestedConsumer(
    IEmailSender emailSender,
    IOptions<AuthOptions> auth,
    ILogger<PasswordResetRequestedConsumer> logger) : IConsumer<PasswordResetRequestedEvent>
{
    public async Task Consume(ConsumeContext<PasswordResetRequestedEvent> context)
    {
        var msg = context.Message;

        // The link opens this service's reset page at its public address.
        await emailSender.SendPasswordResetAsync(msg.Email, ResetLink.For(auth.Value.PublicAddress, msg), context.CancellationToken);

        IdentityLog.PasswordResetEmailSent(logger, msg.UserId);
    }
}
