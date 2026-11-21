namespace TurnBasedGame.IdentityService.Infrastructure.Services;

/// <summary>
/// The email provider (the <c>Resend</c> section) — the deployment's environment, never committed to git: the address of
/// its API (Resend in production, its stub everywhere else), the key, the sender and the confirmation template.
/// </summary>
public sealed class ResendOptions
{
    public const string SectionName = "Resend";

    /// <summary>The API's base address: https, or plain http only when it is local.</summary>
    public string ApiUrl { get; init; } = string.Empty;

    public string ApiKey { get; init; } = string.Empty;

    /// <summary>The sender's display name; empty sends the address alone.</summary>
    public string SenderName { get; init; } = string.Empty;

    public string SenderEmail { get; init; } = string.Empty;

    /// <summary>
    /// Resend template ID (Guid or alias) used for the confirmation email. The template
    /// must declare a <c>{{ confirmationUrl }}</c> variable.
    /// </summary>
    public string ConfirmationTemplateId { get; init; } = string.Empty;
}
