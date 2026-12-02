using FluentAssertions;
using NUnit.Framework;
using TurnBasedGame.IdentityService.Domain.Entities;

namespace TurnBasedGame.IdentityService.Domain.Tests.Entities;

/// <summary>
/// The lock of a pair of an account and a client network: a row of wrong passwords locks it, each next lock twice as long
/// as the one before, at most the rule's longest; nothing counts while it is locked.
/// </summary>
[TestFixture]
public sealed class PasswordLockoutTests
{
    private static readonly DateTime Start = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);

    // The service's own setting: five in a row, five minutes, at most a day.
    private static readonly LockoutRule Rule = new(5, TimeSpan.FromMinutes(5), TimeSpan.FromDays(1));

    [Test]
    public void EachNextLock_ShouldLastTwiceAsLong_AtMostTheLongest()
    {
        var minutes = Enumerable.Range(1, 12).Select(lockout => Rule.DurationOf(lockout).TotalMinutes);

        minutes.Should().Equal(5, 10, 20, 40, 80, 160, 320, 640, 1280, 1440, 1440, 1440);
    }

    [Test]
    public void ALockFarInTheRow_ShouldStillLastTheLongest() =>
        Rule.DurationOf(int.MaxValue).Should().Be(Rule.MaxDuration);

    [Test]
    public void TheRowsLastWrongPassword_ShouldLockThePair_AndTheCountStartAgain()
    {
        var pair = PasswordLockout.Start(Guid.NewGuid(), "203.0.113.7");

        var lockedBefore = FailTimes(pair, Rule.MaxFailedAttempts - 1, Start);
        var beforeTheLast = pair.IsLocked(Start);
        var lockedByTheLast = pair.Fail(Start, Rule);

        lockedBefore.Should().BeFalse("none before the row's last locked the pair");
        beforeTheLast.Should().BeFalse();
        lockedByTheLast.Should().BeTrue("the row's last says it locked the pair");
        pair.IsLocked(Start).Should().BeTrue();
        pair.LockedUntilUtc.Should().Be(Start + Rule.Duration);
        pair.Lockouts.Should().Be(1);
        pair.FailedAttempts.Should().Be(0);
        pair.LastFailureAtUtc.Should().Be(Start);
        pair.IsLocked(Start + Rule.Duration).Should().BeFalse("a lock ends at its moment");
    }

    [Test]
    public void AWrongPasswordWhileLocked_ShouldCountForNothing()
    {
        var pair = PasswordLockout.Start(Guid.NewGuid(), "203.0.113.7");
        FailTimes(pair, Rule.MaxFailedAttempts, Start);
        var later = Start + TimeSpan.FromMinutes(1);

        var lockedAgain = FailTimes(pair, Rule.MaxFailedAttempts, later);

        lockedAgain.Should().BeFalse("a locked pair is not locked again");
        pair.LockedUntilUtc.Should().Be(Start + Rule.Duration, "the lock is not made longer");
        pair.FailedAttempts.Should().Be(0);
        pair.Lockouts.Should().Be(1);
        pair.LastFailureAtUtc.Should().Be(Start, "the pair is forgotten a while after its last counted wrong password");
    }

    [Test]
    public void TheNextRowAfterALock_ShouldLockThePairTwiceAsLong()
    {
        var pair = PasswordLockout.Start(Guid.NewGuid(), "2001:db8:1:2::/64");
        FailTimes(pair, Rule.MaxFailedAttempts, Start);
        var afterTheLock = Start + Rule.Duration;

        FailTimes(pair, Rule.MaxFailedAttempts, afterTheLock);

        pair.Lockouts.Should().Be(2);
        pair.LockedUntilUtc.Should().Be(afterTheLock + (2 * Rule.Duration));
    }

    /// <summary>Counts <paramref name="times"/> wrong passwords; whether any of them locked the pair.</summary>
    private static bool FailTimes(PasswordLockout pair, int times, DateTime nowUtc)
    {
        var locked = false;
        for (var attempt = 0; attempt < times; attempt++)
        {
            locked |= pair.Fail(nowUtc, Rule);
        }

        return locked;
    }
}
