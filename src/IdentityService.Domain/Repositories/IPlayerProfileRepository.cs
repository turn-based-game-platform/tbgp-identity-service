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

    /// <summary>Resolves profiles for a set of user ids (for the BFF online-players list).</summary>
    Task<List<PlayerProfile>> GetByUserIdsAsync(IReadOnlyCollection<Guid> userIds, CancellationToken ct = default);

    Task<(List<PlayerProfile> Items, int TotalCount)> GetPaginatedAsync(int page, int pageSize, CancellationToken ct = default);
}
