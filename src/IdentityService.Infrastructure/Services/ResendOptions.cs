namespace TurnBasedGame.IdentityService.Infrastructure.Services;

/// <summary>
/// The email provider (the <c>Resend</c> section). The deployment's environment, never committed to git: the address of
/// its API (Resend in production, its stub everywhere else), the key and the sender. The service's behaviour, committed:
/// how long a call waits for the provider, and the templates its emails are made of.
/// </summary>
public sealed class ResendOptions
{
    public const string SectionName = "Resend";

    /// <summary>
    /// How long a call to the provider waits for its answer — past it the call fails, and the consumer retries it on its
    /// ladder; the consumer holds its inbox's transaction meanwhile.
    /// </summary>
    public TimeSpan Timeout { get; init; }

    /// <summary>The API's base address: https, or plain http only when it is local.</summary>
    public string ApiUrl { get; init; } = string.Empty;

    public string ApiKey { get; init; } = string.Empty;

    /// <summary>The sender's display name; empty sends the address alone.</summary>
    public string SenderName { get; init; } = string.Empty;

    public string SenderEmail { get; init; } = string.Empty;

    /// <summary>The provider's templates the service's emails are made of.</summary>
    public EmailTemplates Templates { get; init; } = new();
}

/// <summary>
/// The provider's templates, each named by its alias — the same in every environment (the stub takes any alias): what an
/// email says lives in the provider, under the alias the service names here, with the variables the service fills.
/// </summary>
public sealed class EmailTemplates
{
    /// <summary>The confirmation email; its one variable is <c>confirmationUrl</c>.</summary>
    public string Confirmation { get; init; } = string.Empty;

    /// <summary>The password reset email; its one variable is <c>resetUrl</c>.</summary>
    public string PasswordReset { get; init; } = string.Empty;

    /// <summary>The email telling an account its password was reset; its one variable is <c>forgotPasswordUrl</c>.</summary>
    public string PasswordResetNotice { get; init; } = string.Empty;

    /// <summary>The email to a new address of an account; its one variable is <c>confirmationUrl</c>.</summary>
    public string EmailChange { get; init; } = string.Empty;

    /// <summary>
    /// The email telling an account's previous address it was changed; its variables are <c>newEmail</c>, masked, and
    /// <c>revertUrl</c>, the link that gives the previous address back.
    /// </summary>
    public string EmailChangeNotice { get; init; } = string.Empty;

    /// <summary>The email whose link adds a passkey to the account; its one variable is <c>confirmationUrl</c>.</summary>
    public string PasskeyAddition { get; init; } = string.Empty;

    /// <summary>The email whose link removes one of the account's passkeys; its one variable is <c>confirmationUrl</c>.</summary>
    public string PasskeyRemoval { get; init; } = string.Empty;

    /// <summary>
    /// The email telling an account someone tried to take its address; its variables are <c>attempt</c> — what was tried,
    /// a phrase the template's sentence takes ("Someone just tried to …") — and <c>forgotPasswordUrl</c>.
    /// </summary>
    public string AddressAttemptNotice { get; init; } = string.Empty;
}
