namespace TurnBasedGame.IdentityService.Api.Pages;

/// <summary>
/// The platform's brand on the account pages (the <c>Branding</c> section) — the deployment's environment: the code and
/// the image carry none, so a change of the brand is a change of the environment and a restart.
/// </summary>
public sealed class BrandingOptions
{
    public const string SectionName = "Branding";

    /// <summary>The platform's name, in every page's title and above its heading.</summary>
    public string Name { get; init; } = string.Empty;
}
