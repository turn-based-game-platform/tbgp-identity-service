using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Resend;
using TurnBasedGame.IdentityService.Application.Abstractions;
using TurnBasedGame.IdentityService.Infrastructure.Logging;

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

        var response = await SendAsync(message, ct);

        if (!response.Success)
        {
            // A connection refused or broken brings no answer at all: the provider did not answer, it refused nothing.
            if (NoAnswer(response.Exception))
            {
                IdentityLog.ProviderUnavailable(logger, response.Exception!.Message);
                throw new InvalidOperationException("Resend could not be reached for the confirmation email.", response.Exception);
            }

            IdentityLog.ProviderRefused(logger, response.Exception?.Message);
            throw new InvalidOperationException("Resend failed to send the confirmation email.", response.Exception);
        }

        IdentityLog.ProviderAccepted(logger, response.Content);
    }

    /// <summary>Whether a failed call got no answer — a transport failure, which carries no HTTP status.</summary>
    private static bool NoAnswer(Exception? error)
    {
        for (var current = error; current is not null; current = current.InnerException)
        {
            if (current is HttpRequestException { StatusCode: null })
            {
                return true;
            }
        }

        return false;
    }

    // The SDK reports a failed call in its response, but lets its client's timeout through as a cancellation: told
    // apart from a cancelled request, it is a provider that did not answer, and the send fails as such (retried).
    private async Task<ResendResponse<Guid>> SendAsync(EmailMessage message, CancellationToken ct)
    {
        try
        {
            return await resend.EmailSendAsync(message, ct);
        }
        catch (TaskCanceledException cancelled) when (cancelled.InnerException is TimeoutException timeout && !ct.IsCancellationRequested)
        {
            IdentityLog.ProviderUnavailable(logger, timeout.Message);
            throw new TimeoutException($"Resend did not answer the confirmation email within {_options.Timeout}.", cancelled);
        }
    }
}
