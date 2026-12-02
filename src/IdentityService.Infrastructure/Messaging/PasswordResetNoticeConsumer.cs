using MassTransit;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TurnBasedGame.IdentityService.Application.Abstractions;
using TurnBasedGame.IdentityService.Application.Auth;
using TurnBasedGame.IdentityService.Infrastructure.Logging;

namespace TurnBasedGame.IdentityService.Infrastructure.Messaging;

/// <summary>
/// Consumes <c>identity-service.password-reset-notice-requested</c> and tells the account its password was reset, via
/// <see cref="IEmailSender"/>, with the page to start again from if it was not its owner.
/// </summary>
public sealed class PasswordResetNoticeConsumer(
    IEmailSender emailSender,
    IOptions<AuthOptions> auth,
    ILogger<PasswordResetNoticeConsumer> logger) : IConsumer<PasswordResetNoticeRequestedEvent>
{
    public async Task Consume(ConsumeContext<PasswordResetNoticeRequestedEvent> context)
    {
        var msg = context.Message;

        await emailSender.SendPasswordResetNoticeAsync(
            msg.Email, ResetLink.ToForgotPassword(auth.Value.PublicAddress), context.CancellationToken);

        IdentityLog.PasswordResetNoticeSent(logger, msg.UserId);
    }
}
