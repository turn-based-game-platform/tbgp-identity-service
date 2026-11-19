namespace TurnBasedGame.IdentityService.Infrastructure.Auth;

/// <summary>
/// The BFFs' OpenIddict clients, bound from the "Clients" section — the deployment's environment, the same values the
/// BFFs themselves read (<c>Bff:RedirectUri</c>, <c>Bff:ClientSecret</c>). Checked at startup; the client seeder brings
/// the clients in the database up to them at every start.
/// </summary>
public sealed class ClientsOptions
{
    public const string SectionName = "Clients";

    /// <summary>The player app's BFF (<c>user-bff</c>).</summary>
    public ClientSettings UserBff { get; init; } = new();

    /// <summary>The admin app's BFF (<c>admin-bff</c>), the only client allowed the admin scope.</summary>
    public ClientSettings AdminBff { get; init; } = new();
}

/// <summary>One confidential client: where the sign-in returns to and the secret it proves itself with.</summary>
public sealed class ClientSettings
{
    /// <summary>The BFF's sign-in return address (<c>…/signin-oidc</c>): https, or plain http only when it is local.</summary>
    public string RedirectUri { get; init; } = string.Empty;

    public string ClientSecret { get; init; } = string.Empty;
}
