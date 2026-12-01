using TurnBasedGame.IdentityService.Domain.Entities;

namespace TurnBasedGame.IdentityService.Domain.Repositories;

public interface IEmailChangeRevertRepository
{
    Task AddAsync(EmailChangeRevert revert, CancellationToken ct = default);

    Task<EmailChangeRevert?> GetByIdAsync(Guid id, CancellationToken ct = default);

    /// <summary>The account's ways back of the changes made after <paramref name="changedAtUtc"/> that still work.</summary>
    Task<List<EmailChangeRevert>> GetLaterAsync(Guid accountId, DateTime changedAtUtc, CancellationToken ct = default);

    /// <summary>Removes every way back whose lifetime ended by <paramref name="nowUtc"/>, used or not; returns how many.</summary>
    Task<int> RemoveExpiredAsync(DateTime nowUtc, CancellationToken ct = default);
}
