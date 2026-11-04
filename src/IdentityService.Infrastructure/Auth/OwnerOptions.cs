namespace TurnBasedGame.IdentityService.Infrastructure.Auth;

/// <summary>
/// The platform's owner, bound from the "Owner" configuration section and read only to seed the owner while there is
/// none (<see cref="OwnerSeeder"/>). The section is never committed with real values: in production it comes from the
/// deployment's secrets, on the local stack from the AppHost (D44). The password is a first one, which the owner
/// changes.
/// </summary>
public sealed class OwnerOptions
{
    public const string SectionName = "Owner";

    public string? Email { get; init; }

    public string? Password { get; init; }

    public string? DisplayName { get; init; }

    /// <summary>Whether the section names an owner at all — then it must name one completely.</summary>
    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(Email) || !string.IsNullOrWhiteSpace(Password) || !string.IsNullOrWhiteSpace(DisplayName);
}
