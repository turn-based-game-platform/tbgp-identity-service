using Microsoft.Extensions.Logging;
using TurnBasedGame.IdentityService.Application.Abstractions;

namespace TurnBasedGame.IdentityService.Infrastructure.Services;

/// <summary>
/// MVP email stub: logs the confirmation link instead of sending a real email.
/// A real SMTP provider (MailKit) replaces this later without touching Application/Domain.
/// </summary>
public sealed class LoggingEmailSender(ILogger<LoggingEmailSender> logger) : IEmailSender
{
    public Task SendConfirmationAsync(string email, string token, CancellationToken ct = default)
    {
        logger.LogInformation(
            "Email confirmation for {Email}: token {Token}",
            email, token);
        return Task.CompletedTask;
    }
}