using TurnBasedGame.IdentityService.Domain.Entities;
using TurnBasedGame.IdentityService.Domain.Repositories;

namespace TurnBasedGame.IdentityService.Application.Dto;

/// <summary>
/// An account as the registry shows it: its id (its player's too), its e-mail and whether it is confirmed (an
/// unconfirmed account never signed in — possibly junk), its player's names, its status and the moderation details.
/// </summary>
public sealed record AdminAccountDto
{
    /// <summary>The account's id — its player's too.</summary>
    public required Guid Id { get; init; }

    /// <summary>The e-mail address the account signs in with.</summary>
    public required string? Email { get; init; }

    /// <summary>Whether the address is confirmed; an account whose address is not never signed in.</summary>
    public required bool EmailConfirmed { get; init; }

    /// <summary>The player's @-name; unique whatever its case.</summary>
    public required string Nickname { get; init; }

    /// <summary>The player's own name, any language; null without one.</summary>
    public required string? DisplayName { get; init; }

    /// <summary>The version of the player's avatar's images; null without an avatar.</summary>
    public required string? AvatarVersion { get; init; }

    /// <summary>When the account registered, in UTC.</summary>
    public required DateTime RegisteredAtUtc { get; init; }

    /// <summary>Where the account stands.</summary>
    public required PlayerStatus Status { get; init; }

    /// <summary>Whether the account holds the admin's rights (an admin or the owner).</summary>
    public required bool IsAdmin { get; init; }

    /// <summary>Whether the account is banned now.</summary>
    public required bool IsBanned { get; init; }

    /// <summary>The reason an admin gave for the account's last ban, kept after an unban; null when it was never banned.</summary>
    public required string? BanReason { get; init; }

    /// <summary>The admin who banned the account last; null when it was never banned.</summary>
    public required Guid? BannedByAdminId { get; init; }

    /// <summary>When the account was banned last, in UTC; null when it was never banned.</summary>
    public required DateTime? BannedAtUtc { get; init; }

    /// <summary>When the account was closed, in UTC; null while it is not.</summary>
    public required DateTime? DeactivatedAtUtc { get; init; }

    public static AdminAccountDto FromEntry(AccountEntry entry) => new()
    {
        Id = entry.Profile.Id,
        Email = entry.Email,
        EmailConfirmed = entry.EmailConfirmed,
        Nickname = entry.Profile.Nickname,
        DisplayName = entry.Profile.DisplayName,
        AvatarVersion = entry.Profile.AvatarVersion,
        RegisteredAtUtc = entry.Profile.RegisteredAtUtc,
        Status = entry.Profile.Status,
        IsAdmin = entry.Profile.IsAdmin,
        IsBanned = entry.Profile.IsBanned,
        BanReason = entry.Profile.BanReason,
        BannedByAdminId = entry.Profile.BannedByAdminId,
        BannedAtUtc = entry.Profile.BannedAtUtc,
        DeactivatedAtUtc = entry.Profile.DeletedAtUtc
    };
}
