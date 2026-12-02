using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TurnBasedGame.IdentityService.Domain.Entities;

namespace TurnBasedGame.IdentityService.Infrastructure.Data.Configurations;

public sealed class PlayerProfileConfiguration : IEntityTypeConfiguration<PlayerProfile>
{
    /// <summary>One nickname whatever its case (unique), and the registry's order by it: every account.</summary>
    public const string NicknameIndex = "ix_player_profiles_normalized_nickname";

    /// <summary>The registry's newest-first order (by registration, the id closing it): every account.</summary>
    public const string RegisteredIndex = "ix_player_profiles_registered_at_utc_id";

    /// <summary>The registry's search by nickname (trigrams, serving <c>ILIKE '%…%'</c>): every account.</summary>
    public const string NicknameSearchIndex = "ix_player_profiles_nickname_trgm";

    /// <summary>The registry's search by display name (trigrams): every account that has one.</summary>
    public const string DisplayNameSearchIndex = "ix_player_profiles_display_name_trgm";

    /// <summary>The picker's feed by nickname: only the rows the picker shows (<see cref="PickerRows"/>).</summary>
    public const string PickerIndex = "ix_player_profiles_picker";

    /// <summary>The picker's search by nickname (trigrams): only the rows the picker shows.</summary>
    public const string PickerNicknameSearchIndex = "ix_player_profiles_picker_nickname_trgm";

    /// <summary>The picker's search by display name (trigrams): only the rows the picker shows.</summary>
    public const string PickerDisplayNameSearchIndex = "ix_player_profiles_picker_display_name_trgm";

    /// <summary>
    /// The accounts never confirmed, by registration — the removal of the expired ones reads only them (<see cref="UnconfirmedRows"/>).
    /// </summary>
    public const string UnconfirmedIndex = "ix_player_profiles_unconfirmed";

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

    /// <summary>The accounts whose address was never confirmed — few among many, removed once they expire.</summary>
    private const string UnconfirmedRows = $"NOT {IsActivatedColumn}";

    public void Configure(EntityTypeBuilder<PlayerProfile> builder)
    {
        builder.ToTable("player_profiles");

        // A player is its account's: one row under the account's id, which the database holds to an account. Only an account
        // never confirmed is ever deleted, its player first, so nothing cascades — the key refuses a player of no account.
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.HasOne<IdentityUser<Guid>>().WithOne().HasForeignKey<PlayerProfile>(x => x.Id).OnDelete(DeleteBehavior.Restrict);

        builder.Property(x => x.Nickname).IsRequired().HasMaxLength(Nicknames.MaxLength);

        // One nickname whatever its case. The normalized form is a key, not text to show, so it is compared byte by byte
        // ("C"): the order of the lists is then the same on every server, whatever the database's locale.
        builder.Property(x => x.NormalizedNickname).IsRequired().HasMaxLength(Nicknames.MaxLength).UseCollation("C");
        builder.HasIndex(x => x.NormalizedNickname).IsUnique().HasDatabaseName(NicknameIndex);

        builder.Property(x => x.DisplayName).HasMaxLength(DisplayNames.MaxLength);

        builder.Property(x => x.AvatarVersion).HasMaxLength(32);
        builder.Property(x => x.RegisteredAtUtc).IsRequired();

        builder.Property(x => x.IsActivated).IsRequired().HasColumnName(IsActivatedColumn);

        // The admin who banned is an account of this database too.
        builder.Property(x => x.IsBanned).IsRequired().HasColumnName(IsBannedColumn);
        builder.Property(x => x.BanReason).HasMaxLength(PlayerProfile.MaxBanReasonLength);
        builder.HasOne<IdentityUser<Guid>>().WithMany().HasForeignKey(x => x.BannedByAdminId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(x => x.BannedAtUtc);
        builder.Property(x => x.UnbannedAtUtc);

        builder.Property(x => x.IsAdmin).IsRequired();
        builder.Property(x => x.ConfirmationEmailRequestedAtUtc);
        builder.Property(x => x.PasswordResetEmailRequestedAtUtc);
        builder.Property(x => x.EmailChangeEmailRequestedAtUtc);
        builder.Property(x => x.AddressAttemptEmailRequestedAtUtc);
        builder.Property(x => x.PasskeyChangeRequestedAtUtc);
        builder.Property(x => x.PasskeyChangeRequestId);

        builder.Property(x => x.IsDeleted).IsRequired().HasColumnName(IsDeletedColumn);
        builder.Property(x => x.DeletedAtUtc);

        // The audit columns' bounds and the `xmin` concurrency token are the platform's convention (PlatformMapping); the
        // audit's actor is the platform's text (an account's id or the system), held to nothing.
        builder.Property(x => x.CreatedAtUtc).IsRequired();
        builder.Property(x => x.UpdatedAtUtc).IsRequired();

        // The player lists. The registry — every account: its newest-first order, its order by nickname (the unique index
        // above), a search by nickname and by display name (trigrams, serving ILIKE '%…%'). The picker — only the players it
        // shows: its keyset by nickname and its searches, all partial.
        // (An index's name in the model is not its name in the database: HasDatabaseName sets that one.)
        builder.HasIndex(x => new { x.RegisteredAtUtc, x.Id }).HasDatabaseName(RegisteredIndex);
        builder.HasIndex(x => x.Nickname, NicknameSearchIndex).HasDatabaseName(NicknameSearchIndex)
            .HasMethod("gin").HasOperators("gin_trgm_ops");
        builder.HasIndex(x => x.DisplayName, DisplayNameSearchIndex).HasDatabaseName(DisplayNameSearchIndex)
            .HasMethod("gin").HasOperators("gin_trgm_ops");
        builder.HasIndex(x => new { x.NormalizedNickname, x.Id }, PickerIndex).HasDatabaseName(PickerIndex)
            .HasFilter(PickerRows);
        builder.HasIndex(x => x.Nickname, PickerNicknameSearchIndex).HasDatabaseName(PickerNicknameSearchIndex)
            .HasMethod("gin").HasOperators("gin_trgm_ops").HasFilter(PickerRows);
        builder.HasIndex(x => x.DisplayName, PickerDisplayNameSearchIndex).HasDatabaseName(PickerDisplayNameSearchIndex)
            .HasMethod("gin").HasOperators("gin_trgm_ops").HasFilter(PickerRows);
        builder.HasIndex(x => x.RegisteredAtUtc, UnconfirmedIndex).HasDatabaseName(UnconfirmedIndex).HasFilter(UnconfirmedRows);

        // Soft-delete: hide deactivated profiles from all reads. The sign-in gate and the account commands opt back in
        // via IgnoreQueryFilters.
        builder.HasQueryFilter(x => !x.IsDeleted);
    }
}
