using TurnBasedGame.IdentityService.Domain.Entities;
using TurnBasedGame.IdentityService.Domain.Repositories;

namespace TurnBasedGame.IdentityService.Application.Dto;

/// <summary>
/// An account as the registry shows it: its id (its player's too), its e-mail and whether it is confirmed (an
/// unconfirmed account never signed in — possibly junk), its player's names, its status and the moderation details.
/// </summary>
public sealed record AdminAccountDto
{
    public Guid Id { get; init; }
    public string? Email { get; init; }
    public bool EmailConfirmed { get; init; }
    public string Nickname { get; init; } = null!;
    public string? DisplayName { get; init; }
    public string? AvatarVersion { get; init; }
    public DateTime RegisteredAtUtc { get; init; }
    public PlayerStatus Status { get; init; }
    public bool IsAdmin { get; init; }
    public bool IsBanned { get; init; }
    public string? BanReason { get; init; }
    public Guid? BannedByAdminId { get; init; }
    public DateTime? BannedAtUtc { get; init; }
    public DateTime? DeactivatedAtUtc { get; init; }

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
