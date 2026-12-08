using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Resend;
using TurnBasedGame.IdentityService.Application.Abstractions;
using TurnBasedGame.IdentityService.Domain.Entities;
using TurnBasedGame.IdentityService.Infrastructure.Logging;

namespace TurnBasedGame.IdentityService.Infrastructure.Services;

/// <summary>
/// Resend transactional email sender backed by the official Resend .NET SDK. Each email is a Resend template named in
/// <see cref="EmailTemplates"/>, filled with its variables: the confirmation email's <c>confirmationUrl</c>, the password
/// reset's <c>resetUrl</c>, the reset notice's <c>forgotPasswordUrl</c>, the e-mail change's <c>confirmationUrl</c>, its
/// notice's <c>newEmail</c> and <c>revertUrl</c>, the passkey addition's and removal's <c>confirmationUrl</c>, the
/// address attempt notice's <c>attempt</c> and <c>forgotPasswordUrl</c>.
/// </summary>
public sealed class ResendEmailSender(
    IResend resend,
    IOptions<ResendOptions> options,
    ILogger<ResendEmailSender> logger) : IEmailSender
{
    private readonly ResendOptions _options = options.Value;

    public Task SendConfirmationAsync(string email, string confirmationUrl, CancellationToken ct = default) =>
        SendTemplateAsync(_options.Templates.Confirmation, email, [("confirmationUrl", confirmationUrl)], ct);

    public Task SendPasswordResetAsync(string email, string resetUrl, CancellationToken ct = default) =>
        SendTemplateAsync(_options.Templates.PasswordReset, email, [("resetUrl", resetUrl)], ct);

    public Task SendPasswordResetNoticeAsync(string email, string forgotPasswordUrl, CancellationToken ct = default) =>
        SendTemplateAsync(_options.Templates.PasswordResetNotice, email, [("forgotPasswordUrl", forgotPasswordUrl)], ct);

    public Task SendEmailChangeAsync(string email, string confirmationUrl, CancellationToken ct = default) =>
        SendTemplateAsync(_options.Templates.EmailChange, email, [("confirmationUrl", confirmationUrl)], ct);

    public Task SendEmailChangeNoticeAsync(string email, string newEmail, string revertUrl, CancellationToken ct = default) =>
        SendTemplateAsync(_options.Templates.EmailChangeNotice, email, [("newEmail", newEmail), ("revertUrl", revertUrl)], ct);

    public Task SendPasskeyAdditionAsync(string email, string confirmationUrl, CancellationToken ct = default) =>
        SendTemplateAsync(_options.Templates.PasskeyAddition, email, [("confirmationUrl", confirmationUrl)], ct);

    public Task SendPasskeyRemovalAsync(string email, string confirmationUrl, CancellationToken ct = default) =>
        SendTemplateAsync(_options.Templates.PasskeyRemoval, email, [("confirmationUrl", confirmationUrl)], ct);

    public Task SendAddressAttemptNoticeAsync(string email, AddressAttempt attempt, string forgotPasswordUrl, CancellationToken ct = default) =>
        SendTemplateAsync(
            _options.Templates.AddressAttemptNotice, email, [("attempt", WhatWasTried(attempt)), ("forgotPasswordUrl", forgotPasswordUrl)], ct);

    /// <summary>
    /// What was tried, as the template's sentence takes it ("Someone just tried to …"): the template has no conditions, so
    /// the one template of both attempts is given the words.
    /// </summary>
    private static string WhatWasTried(AddressAttempt attempt) => attempt switch
    {
        AddressAttempt.Registration => "register a new account with this address",
        AddressAttempt.EmailChange => "change another account's email to this address",
        _ => throw new ArgumentOutOfRangeException(nameof(attempt), attempt, "An attempt the email does not name.")
    };

    private async Task SendTemplateAsync(
        string template, string email, IReadOnlyList<(string Name, string Value)> variables, CancellationToken ct)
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
                TemplateId = template,
                Variables = variables.ToDictionary(pair => pair.Name, object (pair) => pair.Value)
            }
        };

        var response = await SendAsync(template, message, ct);

        if (!response.Success)
        {
            // A connection refused or broken brings no answer at all: the provider did not answer, it refused nothing.
            if (NoAnswer(response.Exception))
            {
                IdentityLog.ProviderUnavailable(logger, template, response.Exception!.Message);
                throw new InvalidOperationException($"Resend could not be reached for the email {template}.", response.Exception);
            }

            IdentityLog.ProviderRefused(logger, template, response.Exception?.Message);
            throw new InvalidOperationException($"Resend failed to send the email {template}.", response.Exception);
        }

        IdentityLog.ProviderAccepted(logger, template, response.Content);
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
    private async Task<ResendResponse<Guid>> SendAsync(string template, EmailMessage message, CancellationToken ct)
    {
        try
        {
            return await resend.EmailSendAsync(message, ct);
        }
        catch (TaskCanceledException cancelled) when (cancelled.InnerException is TimeoutException timeout && !ct.IsCancellationRequested)
        {
            IdentityLog.ProviderUnavailable(logger, template, timeout.Message);
            throw new TimeoutException($"Resend did not answer the email {template} within {_options.Timeout}.", cancelled);
        }
    }
}
