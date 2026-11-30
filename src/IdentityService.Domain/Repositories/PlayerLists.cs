using Platform.Shared.Kernel.Paging;
using TurnBasedGame.IdentityService.Domain.Entities;

namespace TurnBasedGame.IdentityService.Domain.Repositories;

/// <summary>The sort fields the player lists declare — each backed by an index.</summary>
public static class PlayerLists
{
    public const string RegisteredAt = "registeredAt";
    public const string Nickname = "nickname";

    /// <summary>The accounts' registry: newest first unless the admin names another order.</summary>
    public static readonly ListSortSpec AdminSorts = new([RegisteredAt, Nickname], "-" + RegisteredAt);

    /// <summary>The player picker's feed: by nickname — a cursor over (<c>nickname</c>, <c>id</c>).</summary>
    public static readonly ListSortSpec PickerSorts = new([Nickname], Nickname);
}

/// <summary>A row of the accounts' registry: the player, its account's e-mail and whether the e-mail is confirmed.</summary>
public sealed record AccountEntry(PlayerProfile Profile, string? Email, bool EmailConfirmed);
