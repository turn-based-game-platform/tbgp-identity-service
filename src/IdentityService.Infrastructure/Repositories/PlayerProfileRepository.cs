using Microsoft.EntityFrameworkCore;
using TurnBasedGame.IdentityService.Domain.Entities;
using TurnBasedGame.IdentityService.Domain.Repositories;
using TurnBasedGame.IdentityService.Infrastructure.Data;

namespace TurnBasedGame.IdentityService.Infrastructure.Repositories;

public sealed class PlayerProfileRepository(IdentityDbContext context) : IPlayerProfileRepository
{
    public async Task<PlayerProfile?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await context.PlayerProfiles.FindAsync([id], ct).ConfigureAwait(false);
    }

    public async Task<PlayerProfile?> GetByUserIdAsync(Guid userId, CancellationToken ct = default)
    {
        return await context.PlayerProfiles
            .FirstOrDefaultAsync(p => p.UserId == userId, ct).ConfigureAwait(false);
    }

    public async Task AddAsync(PlayerProfile profile, CancellationToken ct = default)
    {
        await context.PlayerProfiles.AddAsync(profile, ct).ConfigureAwait(false);
    }

    public async Task<List<PlayerProfile>> GetOnlinePlayersAsync(CancellationToken ct = default)
    {
        return await context.PlayerProfiles
            .Where(p => !p.IsBanned)
            .OrderBy(p => p.DisplayName)
            .ToListAsync(ct).ConfigureAwait(false);
    }

    public async Task<(List<PlayerProfile> Items, int TotalCount)> GetPaginatedAsync(
        int page, int pageSize, CancellationToken ct = default)
    {
        var query = context.PlayerProfiles.AsNoTracking();
        var totalCount = await query.CountAsync(ct).ConfigureAwait(false);
        var items = await query
            .OrderBy(p => p.RegisteredAtUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct).ConfigureAwait(false);

        return (items, totalCount);
    }
}
