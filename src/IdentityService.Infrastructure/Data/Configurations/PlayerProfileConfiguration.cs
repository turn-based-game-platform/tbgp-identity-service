using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TurnBasedGame.IdentityService.Domain.Entities;

namespace TurnBasedGame.IdentityService.Infrastructure.Data.Configurations;

public sealed class PlayerProfileConfiguration : IEntityTypeConfiguration<PlayerProfile>
{
    /// <summary>The admin registry's search by name (trigrams, serving <c>ILIKE '%…%'</c>): every account.</summary>
    public const string SearchIndex = "ix_player_profiles_display_name_trgm";

    /// <summary>The picker's feed by name: only the rows the picker shows (<see cref="PickerRows"/>).</summary>
    public const string PickerIndex = "ix_player_profiles_picker";

    /// <summary>The picker's search by name (trigrams, serving <c>ILIKE '%…%'</c>): only the rows the picker shows.</summary>
    public const string PickerSearchIndex = "ix_player_profiles_picker_trgm";

    // The columns the partial indexes' condition names — named here once, so the condition cannot drift from them.
    private const string IsActivatedColumn = "is_activated";
    private const string IsBannedColumn = "is_banned";
    private const string IsDeletedColumn = "is_deleted";

    /// <summary>
    /// The rows the picker shows — activated, not banned, not deactivated. A partial index holds only them, so a page
    /// of the picker reads a page of entries however many hidden accounts pile up. EF Core takes an index's condition
    /// only as SQL text (the one place here where it cannot say it itself).
    /// </summary>
    private const string PickerRows = $"{IsActivatedColumn} AND NOT {IsBannedColumn} AND NOT {IsDeletedColumn}";

    public void Configure(EntityTypeBuilder<PlayerProfile> builder)
    {
        builder.ToTable("player_profiles");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();

        builder.Property(x => x.UserId).IsRequired();
        builder.HasIndex(x => x.UserId).IsUnique();

        builder.Property(x => x.DisplayName).IsRequired().HasMaxLength(DisplayNames.MaxLength);

        // One name whatever its case. The normalized form is a key, not text to show, so it is compared byte by byte
        // ("C"): the order of the lists is then the same on every server, whatever the database's locale.
        builder.Property(x => x.NormalizedDisplayName).IsRequired().HasMaxLength(DisplayNames.MaxLength).UseCollation("C");
        builder.HasIndex(x => x.NormalizedDisplayName).IsUnique();

        builder.Property(x => x.AvatarObjectKey).HasMaxLength(500);
        builder.Property(x => x.RegisteredAtUtc).IsRequired();

        builder.Property(x => x.IsActivated).IsRequired().HasColumnName(IsActivatedColumn);

        builder.Property(x => x.IsBanned).IsRequired().HasColumnName(IsBannedColumn);
        builder.Property(x => x.BanReason).HasMaxLength(500);
        builder.Property(x => x.BannedByAdminId);
        builder.Property(x => x.BannedAtUtc);
        builder.Property(x => x.UnbannedAtUtc);

        builder.Property(x => x.IsAdmin).IsRequired();
        builder.Property(x => x.ConfirmationEmailRequestedAtUtc);

        builder.Property(x => x.IsDeleted).IsRequired().HasColumnName(IsDeletedColumn);
        builder.Property(x => x.DeletedAtUtc);

        builder.Property(x => x.CreatedAtUtc).IsRequired();
        builder.Property(x => x.CreatedBy).HasMaxLength(100);
        builder.Property(x => x.UpdatedAtUtc).IsRequired();
        builder.Property(x => x.UpdatedBy).HasMaxLength(100);

        builder.Property<uint>("xmin").IsRowVersion().IsConcurrencyToken();

        // The player lists (lists.en.md). The admin registry — every account: its newest-first order, its order by
        // name (the unique index above), a search by name (trigrams, serving ILIKE '%…%'). The picker — only the
        // players it shows: its keyset by name and its search, both partial.
        // (An index's name in the model is not its name in the database: HasDatabaseName sets that one.)
        builder.HasIndex(x => new { x.RegisteredAtUtc, x.Id });
        builder.HasIndex(x => x.DisplayName, SearchIndex).HasDatabaseName(SearchIndex)
            .HasMethod("gin").HasOperators("gin_trgm_ops");
        builder.HasIndex(x => new { x.NormalizedDisplayName, x.Id }, PickerIndex).HasDatabaseName(PickerIndex)
            .HasFilter(PickerRows);
        builder.HasIndex(x => x.DisplayName, PickerSearchIndex).HasDatabaseName(PickerSearchIndex)
            .HasMethod("gin").HasOperators("gin_trgm_ops").HasFilter(PickerRows);

        // Soft-delete: hide deactivated profiles from all reads. The login gate and admin
        // reactivation opt back in via IgnoreQueryFilters.
        builder.HasQueryFilter(x => !x.IsDeleted);
    }
}
