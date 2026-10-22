namespace TurnBasedGame.IdentityService.Infrastructure.Services;

/// <summary>
/// Resend configuration: API key, sender identity, the confirmation template ID, and
/// the frontend base URL used to build the confirmation link. Bound from the "Resend"
/// configuration section. Secrets (ApiKey) are supplied via user-secrets or environment
/// variables — never committed to git.
/// </summary>
public sealed class ResendOptions
{
    public const string SectionName = "Resend";

    public string ApiKey { get; init; } = string.Empty;
    public string SenderName { get; init; } = string.Empty;
    public string SenderEmail { get; init; } = string.Empty;

    /// <summary>
    /// Resend template ID (Guid or alias) used for the confirmation email. The template
    /// must declare a <c>{{ confirmationUrl }}</c> variable.
    /// </summary>
    public string ConfirmationTemplateId { get; init; } = string.Empty;

    public string ConfirmationBaseUrl { get; init; } = string.Empty;
}
