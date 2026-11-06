using Microsoft.EntityFrameworkCore;
using Platform.Shared.Infrastructure.Persistence;
using Platform.Shared.Kernel.Paging;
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

    public async Task<PlayerProfile?> GetByUserIdIncludingDeactivatedForUpdateAsync(Guid userId, CancellationToken ct = default)
    {
        return await context.PlayerProfiles
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(p => p.UserId == userId, ct);
    }

    public async Task AddAsync(PlayerProfile profile, CancellationToken ct = default)
    {
        await context.PlayerProfiles.AddAsync(profile, ct);
    }

    public async Task<bool> IsDisplayNameTakenAsync(string displayName, Guid? exceptProfileId = null, CancellationToken ct = default)
    {
        var normalized = DisplayNames.Normalize(displayName);
        return await context.PlayerProfiles
            .IgnoreQueryFilters()
            .AnyAsync(p => p.NormalizedDisplayName == normalized && p.Id != exceptProfileId, ct);
    }

    public async Task<PlayerProfile?> GetPublicByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await PlayerProfileLists.Public(context).FirstOrDefaultAsync(p => p.Id == id, ct);
    }

    public async Task<List<PlayerProfile>> GetPublicByUserIdsAsync(IReadOnlyCollection<Guid> userIds, CancellationToken ct = default)
    {
        var ids = userIds as Guid[] ?? userIds.ToArray();
        return await PlayerProfileLists.Public(context)
            .Where(p => ids.Contains(p.UserId))
            .OrderBy(p => p.NormalizedDisplayName)
            .ToListAsync(ct);
    }

    public async Task<OffsetPage<AdminPlayerEntry>> GetAdminRegistryAsync(
        OffsetPageRequest page, string? search, PlayerStatus? status, CancellationToken ct = default)
    {
        var profiles = await PlayerProfileLists.AdminRegistry(context, search, status)
            .ToOffsetPageAsync(PlayerProfileLists.Admin, page, ct);

        // The accounts' e-mails and whether they are confirmed, for this page only (at most a page of ids).
        var userIds = profiles.Items.Select(p => p.UserId).ToArray();
        var accounts = await context.Users.AsNoTracking()
            .Where(u => userIds.Contains(u.Id))
            .Select(u => new { u.Id, u.Email, u.EmailConfirmed })
            .ToDictionaryAsync(u => u.Id, ct);

        return profiles.Map(p => accounts.TryGetValue(p.UserId, out var account)
            ? new AdminPlayerEntry(p, account.Email, account.EmailConfirmed)
            : new AdminPlayerEntry(p, null, false));
    }

    public Task<CursorPage<PlayerProfile>> GetPickerAsync(CursorPageRequest page, string? search, CancellationToken ct = default)
        => PlayerProfileLists.PickerFeed(context, search).ToCursorPageAsync(PlayerProfileLists.Picker, page, ct);
}
