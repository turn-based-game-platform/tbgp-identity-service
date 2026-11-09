using Platform.Shared.Kernel.Paging;
using TurnBasedGame.IdentityService.Domain.Entities;

namespace TurnBasedGame.IdentityService.Domain.Repositories;

public interface IPlayerProfileRepository
{
    Task<PlayerProfile?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<PlayerProfile?> GetByUserIdAsync(Guid userId, CancellationToken ct = default);

    // Bypass the soft-delete query filter — for the login gate (reject deactivated accounts)
    // and admin reactivation (a deactivated profile is otherwise hidden from reads).

    /// <summary>
    /// Read-only, for the login gate: the profile is not tracked, so a change to it — and an event it raises —
    /// is never saved. A command that changes the profile loads it with another method.
    /// </summary>
    Task<PlayerProfile?> GetByUserIdIncludingDeactivatedAsync(Guid userId, CancellationToken ct = default);
    Task<PlayerProfile?> GetByIdIncludingDeactivatedAsync(Guid id, CancellationToken ct = default);

    /// <summary>Tracked, deactivated included — for a command that changes an account whatever its state.</summary>
    Task<PlayerProfile?> GetByUserIdIncludingDeactivatedForUpdateAsync(Guid userId, CancellationToken ct = default);

    Task AddAsync(PlayerProfile profile, CancellationToken ct = default);

    /// <summary>
    /// Whether another account — deactivated ones included — holds <paramref name="displayName"/> in any case
    /// (<see cref="DisplayNames.Normalize"/>); the profile <paramref name="exceptProfileId"/> names is not counted.
    /// </summary>
    Task<bool> IsDisplayNameTakenAsync(string displayName, Guid? exceptProfileId = null, CancellationToken ct = default);

    // The reads players make: for players an account whose e-mail is not confirmed does not exist — it never signed in,
    // and anyone can make one under any name. Admin commands load by id with GetByIdAsync, whatever the account.

    /// <summary>
    /// A profile as players see it, untracked: <c>null</c> for an unknown id and for an account whose e-mail is not
    /// confirmed alike.
    /// </summary>
    Task<PlayerProfile?> GetPublicByIdAsync(Guid id, CancellationToken ct = default);

    /// <summary>
    /// The profiles of a set of user ids (bounded by the caller) as players see them — accounts whose e-mail is not
    /// confirmed left out.
    /// </summary>
    Task<List<PlayerProfile>> GetPublicByUserIdsAsync(IReadOnlyCollection<Guid> userIds, CancellationToken ct = default);

    /// <summary>
    /// A page of the admin registry — deactivated players included: those whose name or e-mail contains
    /// <paramref name="search"/>, in <paramref name="status"/>, in the order the page names (<see cref="PlayerLists.AdminSorts"/>).
    /// </summary>
    Task<OffsetPage<AdminPlayerEntry>> GetAdminRegistryAsync(
        OffsetPageRequest page, string? search, PlayerStatus? status, CancellationToken ct = default);

    /// <summary>
    /// A page of the player picker — a feed of players to find and invite (banned and deactivated excluded): those
    /// whose name contains <paramref name="search"/>, by name (<see cref="PlayerLists.PickerSorts"/>).
    /// </summary>
    Task<CursorPage<PlayerProfile>> GetPickerAsync(CursorPageRequest page, string? search, CancellationToken ct = default);
}
