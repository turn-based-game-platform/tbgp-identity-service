using Platform.Shared.Kernel.Domain;
using Platform.Shared.Kernel.Primitives;

namespace TurnBasedGame.IdentityService.Domain.Entities;

/// <summary>
/// The wrong passwords given for one account from one client network, and the locks they earned — a pair of its own, so a
/// stranger's guesses lock the stranger's network out of the account, never its owner on another one. The rule's number
/// of wrong passwords in a row locks the pair, each next lock twice as long as the one before, at most the rule's longest;
/// while it is locked nothing counts and a right password opens nothing. A right password forgets the pair, and the
/// scheduler forgets it a while after its last wrong password, its locks with it.
/// </summary>
public sealed class PasswordLockout : Entity<Guid>
{
    /// <summary>The longest network key kept — well past the longest there is, an IPv6 /64 in its text form.</summary>
    public const int MaxNetworkLength = 64;

    public Guid AccountId { get; private set; }

    /// <summary>The client network the wrong passwords came from: an IPv4 address, or an IPv6 /64 (<c>2001:db8:1:2::/64</c>).</summary>
    public string Network { get; private set; } = null!;

    /// <summary>The wrong passwords since the pair's last lock, or since its first.</summary>
    public int FailedAttempts { get; private set; }

    /// <summary>How many times the pair was locked — each next lock lasts twice as long.</summary>
    public int Lockouts { get; private set; }

    /// <summary>Until when the pair is locked; null before its first lock.</summary>
    public DateTime? LockedUntilUtc { get; private set; }

    /// <summary>When the last wrong password counted — the scheduler forgets the pair a while after it.</summary>
    public DateTime LastFailureAtUtc { get; private set; }

    private PasswordLockout() { }

    private PasswordLockout(Guid id) : base(id) { }

    /// <summary>The pair of an account and a network no wrong password counted for yet.</summary>
    public static PasswordLockout Start(Guid accountId, string network) =>
        new(GuidV7.NewGuid()) { AccountId = accountId, Network = network };

    public bool IsLocked(DateTime nowUtc) => LockedUntilUtc > nowUtc;

    /// <summary>
    /// Counts a wrong password given at <paramref name="nowUtc"/>: none while the pair is locked; the last of the rule's row
    /// locks it, and the count starts again. Returns whether this one locked the pair.
    /// </summary>
    public bool Fail(DateTime nowUtc, LockoutRule rule)
    {
        if (IsLocked(nowUtc))
        {
            return false;
        }

        LastFailureAtUtc = nowUtc;
        if (++FailedAttempts < rule.MaxFailedAttempts)
        {
            return false;
        }

        FailedAttempts = 0;
        LockedUntilUtc = nowUtc + rule.DurationOf(++Lockouts);
        return true;
    }
}

/// <summary>
/// When wrong passwords lock a pair of an account and a network: <see cref="MaxFailedAttempts"/> in a row, the first lock
/// lasting <see cref="Duration"/>, each next one twice the one before, at most <see cref="MaxDuration"/>.
/// </summary>
public sealed record LockoutRule(int MaxFailedAttempts, TimeSpan Duration, TimeSpan MaxDuration)
{
    /// <summary>How long the pair's <paramref name="lockout"/>-th lock lasts, the first being 1.</summary>
    public TimeSpan DurationOf(int lockout)
    {
        // Doubled one lock at a time, so a lock far in the row stops at the longest instead of overflowing.
        var duration = Duration;
        for (long next = 2; next <= lockout && duration < MaxDuration; next++)
        {
            duration += duration;
        }

        return duration < MaxDuration ? duration : MaxDuration;
    }
}
