using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TurnBasedGame.IdentityService.Domain.Entities;

namespace TurnBasedGame.IdentityService.Infrastructure.Data.Configurations;

public sealed class PlayerProfileConfiguration : IEntityTypeConfiguration<PlayerProfile>
{
    public void Configure(EntityTypeBuilder<PlayerProfile> builder)
    {
        builder.ToTable("player_profiles");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();

        builder.Property(x => x.UserId).IsRequired();
        builder.HasIndex(x => x.UserId).IsUnique();

        builder.Property(x => x.DisplayName).IsRequired().HasMaxLength(50);
        builder.Property(x => x.AvatarObjectKey).HasMaxLength(500);
        builder.Property(x => x.RegisteredAtUtc).IsRequired();

        builder.Property(x => x.IsBanned).IsRequired();
        builder.Property(x => x.BanReason).HasMaxLength(500);
        builder.Property(x => x.BannedByAdminId);
        builder.Property(x => x.BannedAtUtc);
        builder.Property(x => x.UnbannedAtUtc);

        builder.Property(x => x.IsAdmin).IsRequired();
        builder.Property(x => x.ConfirmationEmailRequestedAtUtc);

        builder.Property(x => x.IsDeleted).IsRequired().HasColumnName("is_deleted");
        builder.Property(x => x.DeletedAtUtc).HasColumnName("deleted_at_utc");

        builder.Property(x => x.CreatedAtUtc).IsRequired();
        builder.Property(x => x.CreatedBy).HasMaxLength(100);
        builder.Property(x => x.UpdatedAtUtc).IsRequired();
        builder.Property(x => x.UpdatedBy).HasMaxLength(100);

        builder.Property<uint>("xmin").IsRowVersion().IsConcurrencyToken();

        // Soft-delete: hide deactivated profiles from all reads. The login gate and admin
        // reactivation opt back in via IgnoreQueryFilters.
        builder.HasQueryFilter(x => !x.IsDeleted);
    }
}
