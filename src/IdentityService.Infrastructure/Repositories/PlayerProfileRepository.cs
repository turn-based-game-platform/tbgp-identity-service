using Microsoft.EntityFrameworkCore;
using TurnBasedGame.IdentityService.Domain.Entities;
using TurnBasedGame.IdentityService.Domain.Repositories;
using TurnBasedGame.IdentityService.Infrastructure.Data;

namespace TurnBasedGame.IdentityService.Infrastructure.Repositories;

public sealed class PlayerProfileRepository(IdentityDbContext context) : IPlayerProfileRepository
{
    public async Task<PlayerProfile?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await context.PlayerProfiles.FindAsync([id], ct);
    }

    public async Task<PlayerProfile?> GetByUserIdAsync(Guid userId, CancellationToken ct = default)
    {
        return await context.PlayerProfiles
            .FirstOrDefaultAsync(p => p.UserId == userId, ct);
    }

    public async Task<PlayerProfile?> GetByUserIdIncludingDeactivatedAsync(Guid userId, CancellationToken ct = default)
    {
        return await context.PlayerProfiles
            .AsNoTracking()
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(p => p.UserId == userId, ct);
    }

    public async Task<PlayerProfile?> GetByIdIncludingDeactivatedAsync(Guid id, CancellationToken ct = default)
    {
        return await context.PlayerProfiles
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(p => p.Id == id, ct);
    }

    public async Task AddAsync(PlayerProfile profile, CancellationToken ct = default)
    {
        await context.PlayerProfiles.AddAsync(profile, ct);
    }

    public async Task<List<PlayerProfile>> GetByUserIdsAsync(IReadOnlyCollection<Guid> userIds, CancellationToken ct = default)
    {
        var ids = userIds as Guid[] ?? userIds.ToArray();
        return await context.PlayerProfiles
            .AsNoTracking()
            .Where(p => ids.Contains(p.UserId))
            .OrderBy(p => p.DisplayName)
            .ToListAsync(ct);
    }

    public async Task<(List<PlayerProfile> Items, int TotalCount)> GetPaginatedAsync(
        int page, int pageSize, CancellationToken ct = default)
    {
        var query = context.PlayerProfiles.AsNoTracking();
        var totalCount = await query.CountAsync(ct);
        var items = await query
            .OrderBy(p => p.RegisteredAtUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        return (items, totalCount);
    }
}
