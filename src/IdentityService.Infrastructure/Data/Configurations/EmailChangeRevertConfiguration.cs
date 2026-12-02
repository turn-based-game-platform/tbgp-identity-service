using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TurnBasedGame.IdentityService.Domain.Entities;

namespace TurnBasedGame.IdentityService.Infrastructure.Data.Configurations;

/// <summary>
/// The ways back of the e-mail changes: gone with their account (an account never confirmed is removed outright), read by
/// id and by the account's later changes (<see cref="AccountChanges"/>), removed by the end of their lifetime
/// (<see cref="ExpiryIndex"/>).
/// </summary>
public sealed class EmailChangeRevertConfiguration : IEntityTypeConfiguration<EmailChangeRevert>
{
    public const string AccountChanges = "ix_email_change_reverts_account_changes";

    /// <summary>Every way back by the end of its lifetime — the scheduler's removal reads it.</summary>
    public const string ExpiryIndex = "ix_email_change_reverts_expiry";

    public void Configure(EntityTypeBuilder<EmailChangeRevert> builder)
    {
        builder.HasKey(x => x.Id);
        builder.HasOne<IdentityUser<Guid>>().WithMany().HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.Cascade);
        builder.Property(x => x.PreviousEmail).IsRequired().HasMaxLength(EmailAddresses.MaxLength);
        builder.Property(x => x.TokenHash).IsRequired().HasMaxLength(64);
        builder.Property(x => x.ChangedAtUtc).IsRequired();
        builder.Property(x => x.ExpiresAtUtc).IsRequired();
        builder.Property(x => x.UsedAtUtc);
        builder.PrimitiveCollection(x => x.KeptPasskeyIds).IsRequired();
        builder.HasIndex(x => new { x.AccountId, x.ChangedAtUtc }, AccountChanges).HasDatabaseName(AccountChanges);
        builder.HasIndex(x => x.ExpiresAtUtc, ExpiryIndex).HasDatabaseName(ExpiryIndex);
    }
}
