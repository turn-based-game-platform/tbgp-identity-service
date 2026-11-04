namespace TurnBasedGame.IdentityService.Domain.Entities;

/// <summary>
/// An account's place in the platform's roles, the highest it holds. The roles live in the account system; the owner
/// is made by the seed only and manages the admins.
/// </summary>
public enum AccountRole
{
    Player,
    Admin,
    Owner
}

public static class AccountRoleExtensions
{
    /// <summary>
    /// Whether the role carries the admin's rights — an admin, or the owner, who holds every right an admin has. The
    /// one rule behind the admin scope, the admin badge and the protection of admins from other admins.
    /// </summary>
    public static bool HoldsAdminRights(this AccountRole role) => role is AccountRole.Admin or AccountRole.Owner;
}
