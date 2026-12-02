using TurnBasedGame.IdentityService.Domain.Entities;

namespace TurnBasedGame.IdentityService.Application.Dto;

/// <summary>
/// A player's profile as any signed-in player sees it, under the player's id — its account's, the one every service
/// knows the player by. Why and when a player was banned is moderation data — only the accounts' registry shows it.
/// </summary>
public sealed record PlayerProfileDto
{
    public Guid Id { get; init; }

    /// <summary>The @-name the player is known by everywhere; unique whatever its case.</summary>
    public string Nickname { get; init; } = null!;

    /// <summary>The player's own name, any language; null without one.</summary>
    public string? DisplayName { get; init; }

    /// <summary>
    /// The version of the avatar's images, null without an avatar: its address is
    /// <c>/players/{id}/avatar?size=64|128|256&amp;v={version}</c>, cached by a browser for good.
    /// </summary>
    public string? AvatarVersion { get; init; }

    public DateTime RegisteredAtUtc { get; init; }
    public bool IsBanned { get; init; }

    /// <summary>The admin badge: the account holds the admin's rights (an admin or the owner).</summary>
    public bool IsAdmin { get; init; }

    public static PlayerProfileDto FromEntity(PlayerProfile entity) => new()
    {
        Id = entity.Id,
        Nickname = entity.Nickname,
        DisplayName = entity.DisplayName,
        AvatarVersion = entity.AvatarVersion,
        RegisteredAtUtc = entity.RegisteredAtUtc,
        IsBanned = entity.IsBanned,
        IsAdmin = entity.IsAdmin
    };
}
