namespace TurnBasedGame.IdentityService.Infrastructure.Auth;

/// <summary>
/// The account roles (ASP.NET Core Identity role names). An account is a player, an admin or both; every
/// confirmed account may play, so there is no separate player role.
/// </summary>
public static class AccountRoles
{
    public const string Admin = "Admin";
}
