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

    Task AddAsync(PlayerProfile profile, CancellationToken ct = default);

    /// <summary>Resolves the profiles of a set of user ids (bounded by the caller).</summary>
    Task<List<PlayerProfile>> GetByUserIdsAsync(IReadOnlyCollection<Guid> userIds, CancellationToken ct = default);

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
