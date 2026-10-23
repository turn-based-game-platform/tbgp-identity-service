using TurnBasedGame.IdentityService.Domain.Entities;

namespace TurnBasedGame.IdentityService.Domain.Repositories;

public interface IPlayerProfileRepository
{
    Task<PlayerProfile?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<PlayerProfile?> GetByUserIdAsync(Guid userId, CancellationToken ct = default);

    // Bypass the soft-delete query filter — for the login gate (reject deactivated accounts)
    // and admin reactivation (a deactivated profile is otherwise hidden from reads).
    Task<PlayerProfile?> GetByUserIdIncludingDeactivatedAsync(Guid userId, CancellationToken ct = default);
    Task<PlayerProfile?> GetByIdIncludingDeactivatedAsync(Guid id, CancellationToken ct = default);

    Task AddAsync(PlayerProfile profile, CancellationToken ct = default);
    Task<List<PlayerProfile>> GetOnlinePlayersAsync(CancellationToken ct = default);
    Task<(List<PlayerProfile> Items, int TotalCount)> GetPaginatedAsync(int page, int pageSize, CancellationToken ct = default);
}
