namespace TurnBasedGame.IdentityService.Infrastructure.Services;

/// <summary>
/// Resend configuration: API key, sender identity and the confirmation template ID. Bound from the "Resend"
/// configuration section, the deployment's environment — never committed to git.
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
}
