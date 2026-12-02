using TurnBasedGame.IdentityService.Domain.Entities;

namespace TurnBasedGame.IdentityService.Domain.Repositories;

/// <summary>The pairs of an account and a client network that wrong passwords were given from (<see cref="PasswordLockout"/>).</summary>
public interface IPasswordLockoutRepository
{
    /// <summary>Whether the pair is locked at <paramref name="nowUtc"/>.</summary>
    Task<bool> IsLockedAsync(Guid accountId, string network, DateTime nowUtc, CancellationToken ct = default);

    /// <summary>
    /// The pair's record, tracked, held against every other writer of it until the transaction ends — another wrong password
    /// of the pair waits for this one, as does a removal; null when the pair has none. Needs an open transaction.
    /// </summary>
    Task<PasswordLockout?> GetForUpdateAsync(Guid accountId, string network, CancellationToken ct = default);

    Task AddAsync(PasswordLockout lockout, CancellationToken ct = default);

    /// <summary>Forgets the pair: the right password was given from its network.</summary>
    Task ForgiveAsync(Guid accountId, string network, CancellationToken ct = default);

    /// <summary>Forgets every pair of the account: owning it was proved another way (a reset, an address given back, the operator).</summary>
    Task LiftAllAsync(Guid accountId, CancellationToken ct = default);

    /// <summary>Forgets every pair whose last wrong password was before <paramref name="lastFailureBeforeUtc"/>; returns how many.</summary>
    Task<int> ForgetAsync(DateTime lastFailureBeforeUtc, CancellationToken ct = default);
}
