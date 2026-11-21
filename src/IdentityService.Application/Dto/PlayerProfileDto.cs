using TurnBasedGame.IdentityService.Domain.Entities;

namespace TurnBasedGame.IdentityService.Application.Dto;

/// <summary>
/// A player's profile as any signed-in player sees it. Why and when a player was banned is moderation data —
/// only the admin registry shows it.
/// </summary>
public sealed record PlayerProfileDto
{
    public Guid Id { get; init; }
    public Guid UserId { get; init; }
    public string DisplayName { get; init; } = null!;
    /// <summary>
    /// The version of the avatar's images, null without an avatar: its address is
    /// <c>/players/{id}/avatar?size=64|128|256&amp;v={version}</c>, cached by a browser for good.
    /// </summary>
    public string? AvatarVersion { get; init; }

    public DateTime RegisteredAtUtc { get; init; }
    public bool IsBanned { get; init; }

    /// <summary>The admin badge: the player held the admin role at their last sign-in.</summary>
    public bool IsAdmin { get; init; }

    public static PlayerProfileDto FromEntity(PlayerProfile entity) => new()
    {
        Id = entity.Id,
        UserId = entity.UserId,
        DisplayName = entity.DisplayName,
        AvatarVersion = entity.AvatarVersion,
        RegisteredAtUtc = entity.RegisteredAtUtc,
        IsBanned = entity.IsBanned,
        IsAdmin = entity.IsAdmin
    };
}
