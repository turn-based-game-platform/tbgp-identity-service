using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Resend;
using TurnBasedGame.IdentityService.Application.Abstractions;

namespace TurnBasedGame.IdentityService.Infrastructure.Services;

/// <summary>
/// Resend transactional email sender backed by the official Resend .NET SDK. Sends the
/// confirmation email using a Resend template identified by
/// <see cref="ResendOptions.ConfirmationTemplateId"/> and passes the confirmation URL as
/// the <c>confirmationUrl</c> template variable.
/// </summary>
public sealed class ResendEmailSender(
    IResend resend,
    IOptions<ResendOptions> options,
    ILogger<ResendEmailSender> logger) : IEmailSender
{
    private readonly ResendOptions _options = options.Value;

    public async Task SendConfirmationAsync(string email, string confirmationUrl, CancellationToken ct = default)
    {
        var message = new EmailMessage
        {
            From = new EmailAddress
            {
                Email = _options.SenderEmail,
                DisplayName = _options.SenderName
            },
            To = [email],
            Template = new EmailMessageTemplate
            {
                TemplateId = _options.ConfirmationTemplateId,
                Variables = new Dictionary<string, object>
                {
                    ["confirmationUrl"] = confirmationUrl
                }
            }
        };

        var response = await resend.EmailSendAsync(message, ct);

        if (!response.Success)
        {
            logger.LogError(
                "Resend send failed for {Email}: {Error}",
                email, response.Exception?.Message);
            throw new InvalidOperationException(
                $"Resend failed to send confirmation to {email}.", response.Exception);
        }

        logger.LogInformation("Confirmation email sent to {Email}", email);
    }
}
