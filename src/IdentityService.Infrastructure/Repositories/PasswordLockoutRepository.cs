using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage;
using Platform.Shared.Infrastructure.Persistence;
using TurnBasedGame.IdentityService.Domain.Entities;
using TurnBasedGame.IdentityService.Domain.Repositories;
using TurnBasedGame.IdentityService.Infrastructure.Data;

namespace TurnBasedGame.IdentityService.Infrastructure.Repositories;

public sealed class PasswordLockoutRepository(IdentityDbContext context) : IPasswordLockoutRepository
{
    public async Task<bool> IsLockedAsync(Guid accountId, string network, DateTime nowUtc, CancellationToken ct = default) =>
        await Pair(context, accountId, network).AnyAsync(lockout => lockout.LockedUntilUtc > nowUtc, ct);

    public async Task<PasswordLockout?> GetForUpdateAsync(Guid accountId, string network, CancellationToken ct = default)
    {
        // A pair no wrong password counted for yet has no row to hold: two first ones at once would both add one. Its key's
        // lock makes the second wait for the first's commit, then find the record it added.
        await context.Database.LockForTransactionAsync($"password-lockouts:{accountId}:{network}", ct);
        return (await ForUpdate(context, accountId, network).ToListAsync(ct)).SingleOrDefault();
    }

    public async Task AddAsync(PasswordLockout lockout, CancellationToken ct = default) =>
        await context.PasswordLockouts.AddAsync(lockout, ct);

    public async Task ForgiveAsync(Guid accountId, string network, CancellationToken ct = default) =>
        await Pair(context, accountId, network).ExecuteDeleteAsync(ct);

    public async Task LiftAllAsync(Guid accountId, CancellationToken ct = default) =>
        await OfAccount(context, accountId).ExecuteDeleteAsync(ct);

    public async Task<int> ForgetAsync(DateTime lastFailureBeforeUtc, CancellationToken ct = default) =>
        await Forgotten(context, lastFailureBeforeUtc).ExecuteDeleteAsync(ct);

    /// <summary>The pair's record — read by <c>ix_password_lockouts_pair</c>.</summary>
    public static IQueryable<PasswordLockout> Pair(IdentityDbContext context, Guid accountId, string network) =>
        context.PasswordLockouts.Where(lockout => lockout.AccountId == accountId && lockout.Network == network);

    /// <summary>
    /// The pair's record with its row locked until the transaction ends (<c>FOR UPDATE</c>, which EF Core has no form for)
    /// — read by <c>ix_password_lockouts_pair</c>. A removal of it waits for the commit and then sees the pair as it was
    /// left, so the scheduler never forgets a pair a wrong password just counted for. The names come from the model.
    /// </summary>
    public static IQueryable<PasswordLockout> ForUpdate(IdentityDbContext context, Guid accountId, string network)
    {
        var entity = context.Model.FindEntityType(typeof(PasswordLockout))!;
        var table = StoreObjectIdentifier.Table(entity.GetTableName()!, entity.GetSchema());
        var sql = context.GetService<ISqlGenerationHelper>();
        string Column(string property) => sql.DelimitIdentifier(entity.FindProperty(property)!.GetColumnName(table)!);

        var query = "SELECT * FROM " + sql.DelimitIdentifier(table.Name, table.Schema)
            + " WHERE " + Column(nameof(PasswordLockout.AccountId)) + " = {0}"
            + " AND " + Column(nameof(PasswordLockout.Network)) + " = {1}"
            + " FOR UPDATE";
        return context.PasswordLockouts.FromSqlRaw(query, accountId, network);
    }

    /// <summary>Every pair of the account — read by <c>ix_password_lockouts_pair</c>, its leading column.</summary>
    public static IQueryable<PasswordLockout> OfAccount(IdentityDbContext context, Guid accountId) =>
        context.PasswordLockouts.Where(lockout => lockout.AccountId == accountId);

    /// <summary>The pairs whose last wrong password was before the moment — read by <c>ix_password_lockouts_last_failure</c>.</summary>
    public static IQueryable<PasswordLockout> Forgotten(IdentityDbContext context, DateTime lastFailureBeforeUtc) =>
        context.PasswordLockouts.Where(lockout => lockout.LastFailureAtUtc < lastFailureBeforeUtc);
}
