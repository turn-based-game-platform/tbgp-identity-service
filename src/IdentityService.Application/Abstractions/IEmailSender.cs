namespace TurnBasedGame.IdentityService.Application.Abstractions;

/// <summary>
/// Abstraction over outbound email delivery. Keeps the Application layer free of any
/// SMTP/provider specifics. The MVP ships a logging stub; a real provider is wired
/// later without touching Application/Domain code.
/// </summary>
public interface IEmailSender
{
    /// <summary>
    /// Sends an email confirmation message carrying the given token.
    /// </summary>
    Task SendConfirmationAsync(string email, string token, CancellationToken ct = default);
}