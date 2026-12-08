using TurnBasedGame.IdentityService.Domain.Entities;

namespace TurnBasedGame.IdentityService.Application.Dto;

/// <summary>
/// A player's profile as any signed-in player sees it, under the player's id — its account's, the one every service
/// knows the player by. Why and when a player was banned is moderation data — only the accounts' registry shows it.
/// </summary>
public sealed record PlayerProfileDto
{
    /// <summary>The player's id — its account's.</summary>
    public required Guid Id { get; init; }

    /// <summary>The @-name the player is known by everywhere; unique whatever its case.</summary>
    public required string Nickname { get; init; }

    /// <summary>The player's own name, any language; null without one.</summary>
    public required string? DisplayName { get; init; }

    /// <summary>
    /// The version of the avatar's images, null without an avatar: its address is
    /// <c>/players/{id}/avatar?size=64|128|256&amp;v={version}</c>, cached by a browser for good.
    /// </summary>
    public required string? AvatarVersion { get; init; }

    /// <summary>When the player registered, in UTC.</summary>
    public required DateTime RegisteredAtUtc { get; init; }

    /// <summary>Whether an admin banned the player: a banned player cannot sign in.</summary>
    public required bool IsBanned { get; init; }

    /// <summary>The admin badge: the account holds the admin's rights (an admin or the owner).</summary>
    public required bool IsAdmin { get; init; }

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
