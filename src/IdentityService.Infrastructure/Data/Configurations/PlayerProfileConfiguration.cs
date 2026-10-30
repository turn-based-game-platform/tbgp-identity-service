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

        builder.Property(x => x.IsDeleted).IsRequired();
        builder.Property(x => x.DeletedAtUtc);

        builder.Property(x => x.CreatedAtUtc).IsRequired();
        builder.Property(x => x.CreatedBy).HasMaxLength(100);
        builder.Property(x => x.UpdatedAtUtc).IsRequired();
        builder.Property(x => x.UpdatedBy).HasMaxLength(100);

        builder.Property<uint>("xmin").IsRowVersion().IsConcurrencyToken();

        // The player lists (lists.en.md): the registry's orders, the picker's keyset, a search by name (trigrams,
        // serving ILIKE '%…%').
        builder.HasIndex(x => new { x.RegisteredAtUtc, x.Id });
        builder.HasIndex(x => new { x.DisplayName, x.Id });
        builder.HasIndex(x => x.DisplayName, "ix_player_profiles_display_name_trgm")
            .HasMethod("gin").HasOperators("gin_trgm_ops");

        // Soft-delete: hide deactivated profiles from all reads. The login gate and admin
        // reactivation opt back in via IgnoreQueryFilters.
        builder.HasQueryFilter(x => !x.IsDeleted);
    }
}
