using TurnBasedGame.IdentityService.Domain.Entities;

namespace TurnBasedGame.IdentityService.Infrastructure.Auth;

/// <summary>
/// The account roles (ASP.NET Core Identity role names). An account is a player, an admin or the owner; every
/// confirmed account may play, so there is no separate player role. The owner is made by the seed only
/// (<see cref="OwnerSeeder"/>) and holds every admin right without the admin role.
/// </summary>
public static class AccountRoles
{
    public const string Admin = "Admin";

    public const string Owner = "Owner";

    /// <summary>The highest place in the platform's roles that these role names give.</summary>
    public static AccountRole RoleOf(IEnumerable<string> roleNames)
    {
        var names = roleNames as ICollection<string> ?? roleNames.ToList();
        return names.Contains(Owner) ? AccountRole.Owner
            : names.Contains(Admin) ? AccountRole.Admin
            : AccountRole.Player;
    }
}
