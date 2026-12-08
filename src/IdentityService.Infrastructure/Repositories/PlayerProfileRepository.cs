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

    public async Task<PlayerProfile?> GetByIdIncludingDeactivatedAsync(Guid id, CancellationToken ct = default)
    {
        return await context.PlayerProfiles
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(p => p.Id == id, ct);
    }

    public async Task<PlayerProfile?> GetForSignInAsync(Guid id, CancellationToken ct = default)
    {
        return await context.PlayerProfiles
            .AsNoTracking()
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(p => p.Id == id, ct);
    }

    public async Task AddAsync(PlayerProfile profile, CancellationToken ct = default)
    {
        await context.PlayerProfiles.AddAsync(profile, ct);
    }

    public async Task<int> RemoveUnconfirmedAsync(DateTime registeredBeforeUtc, CancellationToken ct = default)
    {
        var expired = await Unconfirmed(context, registeredBeforeUtc).Select(p => p.Id).ToListAsync(ct);
        if (expired.Count == 0)
        {
            return 0;
        }

        // Deleted outright, past the soft delete a player otherwise takes, the player first (its key refuses a player of no
        // account); the account's own rows (claims, logins, tokens, keys) go with it by the account system's cascade. A
        // player confirmed since the read must stay: its delete asks again whether it is unconfirmed — PostgreSQL reads a row
        // another transaction changed anew before it deletes it — and an account goes only once its player has gone.
        await Unconfirmed(context, registeredBeforeUtc).Where(p => expired.Contains(p.Id)).ExecuteDeleteAsync(ct);
        return await context.Users
            .Where(u => expired.Contains(u.Id) && !context.PlayerProfiles.IgnoreQueryFilters().Any(p => p.Id == u.Id))
            .ExecuteDeleteAsync(ct);
    }

    /// <summary>
    /// The players never confirmed that registered before <paramref name="registeredBeforeUtc"/> — read by
    /// <c>ix_player_profiles_unconfirmed</c>.
    /// </summary>
    public static IQueryable<PlayerProfile> Unconfirmed(IdentityDbContext context, DateTime registeredBeforeUtc) =>
        context.PlayerProfiles.IgnoreQueryFilters().Where(p => !p.IsActivated && p.RegisteredAtUtc < registeredBeforeUtc);

    public async Task<bool> IsNicknameTakenAsync(string nickname, Guid? exceptId = null, CancellationToken ct = default)
    {
        var normalized = Nicknames.Normalize(nickname);
        return await context.PlayerProfiles
            .IgnoreQueryFilters()
            .AnyAsync(p => p.NormalizedNickname == normalized && p.Id != exceptId, ct);
    }

    public async Task HoldNicknameAsync(string nickname, CancellationToken ct = default) =>
        await context.Database.LockForTransactionAsync($"player-nicknames:{Nicknames.Normalize(nickname)}", ct);

    public async Task HoldAvatarAsync(Guid playerId, CancellationToken ct = default) =>
        await context.Database.LockForTransactionAsync($"player-avatars:{playerId}", ct);

    public async Task HoldCredentialsAsync(Guid accountId, CancellationToken ct = default) =>
        await context.Database.LockForTransactionAsync($"account-credentials:{accountId}", ct);

    public async Task<PlayerProfile?> GetPublicByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await PlayerProfileLists.Public(context).FirstOrDefaultAsync(p => p.Id == id, ct);
    }

    public async Task<List<PlayerProfile>> GetPublicByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default)
    {
        var wanted = ids as Guid[] ?? ids.ToArray();
        return await PlayerProfileLists.Public(context)
            .Where(p => wanted.Contains(p.Id))
            .OrderBy(p => p.NormalizedNickname)
            .ToListAsync(ct);
    }

    public async Task<OffsetPage<AccountEntry>> GetAccountRegistryAsync(
        OffsetPageRequest page, string? search, PlayerStatus? status, CancellationToken ct = default)
    {
        var profiles = await PlayerProfileLists.AccountRegistry(context, search, status)
            .ToOffsetPageAsync(PlayerProfileLists.Admin, page, ct);

        // The accounts' e-mails and whether they are confirmed, for this page only (at most a page of ids).
        var ids = profiles.Items.Select(p => p.Id).ToArray();
        var accounts = await context.Users.AsNoTracking()
            .Where(u => ids.Contains(u.Id))
            .Select(u => new { u.Id, u.Email, u.EmailConfirmed })
            .ToDictionaryAsync(u => u.Id, ct);

        return profiles.Map(p => accounts.TryGetValue(p.Id, out var account)
            ? new AccountEntry(p, account.Email, account.EmailConfirmed)
            : new AccountEntry(p, null, false));
    }

    public Task<CursorPage<PlayerProfile>> GetPickerAsync(CursorPageRequest page, string? search, CancellationToken ct = default)
        => PlayerProfileLists.PickerFeed(context, search).ToCursorPageAsync(PlayerProfileLists.Picker, page, ct);
}
