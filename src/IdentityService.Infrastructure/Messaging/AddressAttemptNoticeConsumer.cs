using MassTransit;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TurnBasedGame.IdentityService.Application.Abstractions;
using TurnBasedGame.IdentityService.Application.Auth;
using TurnBasedGame.IdentityService.Infrastructure.Logging;

namespace TurnBasedGame.IdentityService.Infrastructure.Messaging;

/// <summary>
/// Consumes <c>identity-service.address-attempt-notice-requested</c> and tells the account someone tried to take its
/// address, via <see cref="IEmailSender"/>, with the page that sets a new password if it was its owner who forgot it.
/// </summary>
public sealed class AddressAttemptNoticeConsumer(
    IEmailSender emailSender,
    IOptions<AuthOptions> auth,
    ILogger<AddressAttemptNoticeConsumer> logger) : IConsumer<AddressAttemptNoticeRequestedEvent>
{
    public async Task Consume(ConsumeContext<AddressAttemptNoticeRequestedEvent> context)
    {
        var msg = context.Message;

        await emailSender.SendAddressAttemptNoticeAsync(
            msg.Email, msg.Attempt, ResetLink.ToForgotPassword(auth.Value.PublicAddress), context.CancellationToken);

        IdentityLog.AddressAttemptNoticeSent(logger, msg.UserId);
    }
}
