namespace TurnBasedGame.IdentityService.Application.Abstractions;

/// <summary>
/// Abstraction over outbound email delivery. Keeps the Application layer free of any
/// SMTP/provider specifics. A real provider (Brevo HTTP API) is wired in Infrastructure
/// without touching Application/Domain code.
/// </summary>
public interface IEmailSender
{
    /// <summary>
    /// Sends an email confirmation message carrying the given confirmation URL.
    /// </summary>
    Task SendConfirmationAsync(string email, string confirmationUrl, CancellationToken ct = default);
}
