using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TurnBasedGame.IdentityService.Domain.Entities;

namespace TurnBasedGame.IdentityService.Infrastructure.Data.Configurations;

/// <summary>
/// The pairs of an account and a client network: one record a pair (<see cref="PairIndex"/>, which every read of an account's
/// pairs takes too), gone with their account, forgotten by the time of their last wrong password (<see cref="LastFailureIndex"/>).
/// </summary>
public sealed class PasswordLockoutConfiguration : IEntityTypeConfiguration<PasswordLockout>
{
    /// <summary>One record a pair — the lookup of a sign-in, and the account's pairs by its leading column.</summary>
    public const string PairIndex = "ix_password_lockouts_pair";

    /// <summary>Every pair by its last wrong password — the scheduler's forgetting reads it.</summary>
    public const string LastFailureIndex = "ix_password_lockouts_last_failure";

    public void Configure(EntityTypeBuilder<PasswordLockout> builder)
    {
        builder.HasKey(x => x.Id);
        builder.HasOne<IdentityUser<Guid>>().WithMany().HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.Cascade);
        builder.Property(x => x.Network).IsRequired().HasMaxLength(PasswordLockout.MaxNetworkLength);
        builder.Property(x => x.FailedAttempts).IsRequired();
        builder.Property(x => x.Lockouts).IsRequired();
        builder.Property(x => x.LockedUntilUtc);
        builder.Property(x => x.LastFailureAtUtc).IsRequired();
        builder.HasIndex(x => new { x.AccountId, x.Network }, PairIndex).IsUnique().HasDatabaseName(PairIndex);
        builder.HasIndex(x => x.LastFailureAtUtc, LastFailureIndex).HasDatabaseName(LastFailureIndex);
    }
}
