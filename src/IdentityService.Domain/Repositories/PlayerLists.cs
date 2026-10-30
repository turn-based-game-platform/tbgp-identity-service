using Platform.Shared.Kernel.Paging;
using TurnBasedGame.IdentityService.Domain.Entities;

namespace TurnBasedGame.IdentityService.Domain.Repositories;

/// <summary>The sort fields the player lists declare — each backed by an index.</summary>
public static class PlayerLists
{
    public const string RegisteredAt = "registeredAt";
    public const string DisplayName = "displayName";

    /// <summary>The admin registry: newest first unless the admin names another order.</summary>
    public static readonly ListSortSpec AdminSorts = new([RegisteredAt, DisplayName], "-" + RegisteredAt);
}

/// <summary>A row of the admin registry: the profile and its account's e-mail.</summary>
public sealed record AdminPlayerEntry(PlayerProfile Profile, string? Email);
