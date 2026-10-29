namespace TurnBasedGame.IdentityService.Application.Auth;

/// <summary>
/// The account pages' settings, bound from the "Auth" configuration section.
/// </summary>
public sealed class AuthOptions
{
    public const string SectionName = "Auth";

    /// <summary>
    /// Where a sign-in lands when it carries no return address to follow — the player app. An absolute URL
    /// (this service has no page of its own to land on); checked at startup.
    /// </summary>
    public string DefaultReturnUrl { get; init; } = string.Empty;

    /// <summary>At most one confirmation email per account within this period (registration included).</summary>
    public TimeSpan ConfirmationEmailCooldown { get; init; } = TimeSpan.FromSeconds(60);

    /// <summary>
    /// How long a confirmation link stays valid. It is the lifespan of ASP.NET Identity's data-protection token
    /// provider, so it would apply to every token of that provider — email confirmation is the only one this
    /// service issues.
    /// </summary>
    public TimeSpan EmailConfirmationTokenLifetime { get; init; } = TimeSpan.FromDays(1);
}
