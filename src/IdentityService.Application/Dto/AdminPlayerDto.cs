using TurnBasedGame.IdentityService.Domain.Entities;
using TurnBasedGame.IdentityService.Domain.Repositories;

namespace TurnBasedGame.IdentityService.Application.Dto;

/// <summary>
/// A player as the admin registry shows them: the account's e-mail and whether it is confirmed (an unconfirmed account
/// never signed in — possibly junk), its status and the moderation details.
/// </summary>
public sealed record AdminPlayerDto
{
    public Guid Id { get; init; }
    public Guid UserId { get; init; }
    public string? Email { get; init; }
    public bool EmailConfirmed { get; init; }
    public string DisplayName { get; init; } = null!;
    public string? AvatarObjectKey { get; init; }
    public DateTime RegisteredAtUtc { get; init; }
    public PlayerStatus Status { get; init; }
    public bool IsAdmin { get; init; }
    public bool IsBanned { get; init; }
    public string? BanReason { get; init; }
    public Guid? BannedByAdminId { get; init; }
    public DateTime? BannedAtUtc { get; init; }
    public DateTime? DeactivatedAtUtc { get; init; }

    public static AdminPlayerDto FromEntry(AdminPlayerEntry entry) => new()
    {
        Id = entry.Profile.Id,
        UserId = entry.Profile.UserId,
        Email = entry.Email,
        EmailConfirmed = entry.EmailConfirmed,
        DisplayName = entry.Profile.DisplayName,
        AvatarObjectKey = entry.Profile.AvatarObjectKey,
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
