using Microsoft.EntityFrameworkCore;
using Platform.Shared.Infrastructure.Persistence;
using TurnBasedGame.IdentityService.Domain.Entities;
using TurnBasedGame.IdentityService.Domain.Repositories;
using TurnBasedGame.IdentityService.Infrastructure.Data;

namespace TurnBasedGame.IdentityService.Infrastructure.Repositories;

public sealed class EmailChangeRevertRepository(IdentityDbContext context) : IEmailChangeRevertRepository
{
    public async Task AddAsync(EmailChangeRevert revert, CancellationToken ct = default) =>
        await context.EmailChangeReverts.AddAsync(revert, ct);

    public async Task<EmailChangeRevert?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
        await context.EmailChangeReverts.FindAsync([id], ct);

    public async Task HoldAsync(Guid id, CancellationToken ct = default) =>
        await context.Database.LockForTransactionAsync($"email-reverts:{id}", ct);

    public async Task<List<EmailChangeRevert>> GetLaterAsync(Guid accountId, DateTime changedAtUtc, CancellationToken ct = default) =>
        await Later(context, accountId, changedAtUtc).ToListAsync(ct);

    public async Task<int> RemoveExpiredAsync(DateTime nowUtc, CancellationToken ct = default) =>
        await Expired(context, nowUtc).ExecuteDeleteAsync(ct);

    /// <summary>
    /// The account's ways back of the changes after <paramref name="changedAtUtc"/> that still work — read by
    /// <c>ix_email_change_reverts_account_changes</c>.
    /// </summary>
    public static IQueryable<EmailChangeRevert> Later(IdentityDbContext context, Guid accountId, DateTime changedAtUtc) =>
        context.EmailChangeReverts.Where(revert =>
            revert.AccountId == accountId && revert.ChangedAtUtc > changedAtUtc && revert.UsedAtUtc == null);

    /// <summary>The ways back whose lifetime ended by <paramref name="nowUtc"/> — read by <c>ix_email_change_reverts_expiry</c>.</summary>
    public static IQueryable<EmailChangeRevert> Expired(IdentityDbContext context, DateTime nowUtc) =>
        context.EmailChangeReverts.Where(revert => revert.ExpiresAtUtc <= nowUtc);
}
