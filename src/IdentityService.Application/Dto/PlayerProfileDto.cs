using TurnBasedGame.IdentityService.Domain.Entities;

namespace TurnBasedGame.IdentityService.Application.Dto;

public sealed record PlayerProfileDto
{
    public Guid Id { get; init; }
    public Guid UserId { get; init; }
    public string DisplayName { get; init; } = null!;
    public string? AvatarObjectKey { get; init; }
    public DateTime RegisteredAtUtc { get; init; }
    public bool IsBanned { get; init; }
    public string? BanReason { get; init; }
    public DateTime? BannedAtUtc { get; init; }

    /// <summary>The admin badge: the player held the admin role at their last sign-in.</summary>
    public bool IsAdmin { get; init; }

    public static PlayerProfileDto FromEntity(PlayerProfile entity) => new()
    {
        Id = entity.Id,
        UserId = entity.UserId,
        DisplayName = entity.DisplayName,
        AvatarObjectKey = entity.AvatarObjectKey,
        RegisteredAtUtc = entity.RegisteredAtUtc,
        IsBanned = entity.IsBanned,
        BanReason = entity.BanReason,
        BannedAtUtc = entity.BannedAtUtc,
        IsAdmin = entity.IsAdmin
    };
}
