using System.Text.RegularExpressions;
using MassTransit;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using OpenIddict.EntityFrameworkCore.Models;
using TurnBasedGame.IdentityService.Domain.Entities;

namespace TurnBasedGame.IdentityService.Infrastructure.Data;

/// <summary>
/// Identity + OpenIddict + product data context. Hosts ASP.NET Core Identity users/roles (the accounts, each the key of
/// its <see cref="PlayerProfile"/>) alongside the product aggregate, the MassTransit transactional outbox and the Data
/// Protection key ring.
/// </summary>
public sealed class IdentityDbContext : IdentityDbContext<IdentityUser<Guid>, IdentityRole<Guid>, Guid>, IDataProtectionKeyContext
{
    /// <summary>The registry's search by e-mail (trigrams, serving <c>ILIKE '%…%'</c>): every account.</summary>
    public const string EmailSearchIndex = "ix_asp_net_users_normalized_email_trgm";

    /// <summary>An address is one account's: the unique index that settles two writes racing past Identity's check.</summary>
    public const string EmailIndex = "ix_asp_net_users_normalized_email";

    public DbSet<PlayerProfile> PlayerProfiles => Set<PlayerProfile>();

    /// <summary>The Data Protection keys, each encrypted under the key ring's certificate (<see cref="Auth.KeyRing"/>).</summary>
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    /// <summary>When each passkey last signed in (<see cref="PasskeySignIn"/>).</summary>
    public DbSet<PasskeySignIn> PasskeySignIns => Set<PasskeySignIn>();

    public DbSet<EmailChangeRevert> EmailChangeReverts => Set<EmailChangeRevert>();

    /// <summary>The pairs of an account and a client network wrong passwords were given from (<see cref="PasswordLockout"/>).</summary>
    public DbSet<PasswordLockout> PasswordLockouts => Set<PasswordLockout>();

    /// <summary>
    /// The version of Identity's schema this context holds — the one with the passkeys' table. Identity reads it from the
    /// application's options (<c>IdentityOptions.Stores</c>), so whatever builds the model gives it there: the service's
    /// registration and the design-time factory alike.
    /// </summary>
    public static readonly Version IdentitySchema = IdentitySchemaVersions.Version3;

    public IdentityDbContext(DbContextOptions<IdentityDbContext> options) : base(options) { }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.ApplyConfigurationsFromAssembly(typeof(IdentityDbContext).Assembly);
        builder.AddTransactionalOutboxEntities();

        // OpenIddict applications/authorizations/scopes/tokens tables.
        builder.UseOpenIddict<Guid>();

        // OpenIddict's hourly pruning looks for entries created before its threshold. An index on the creation date
        // lets it read only those — about an hour's worth — instead of the whole table; the date only grows, so the
        // index is appended to, and a status change never touches it.
        builder.Entity<OpenIddictEntityFrameworkCoreToken<Guid>>()
            .HasIndex(t => t.CreationDate).HasDatabaseName(TokenPruningIndexes.Tokens);
        builder.Entity<OpenIddictEntityFrameworkCoreAuthorization<Guid>>()
            .HasIndex(a => a.CreationDate).HasDatabaseName(TokenPruningIndexes.Authorizations);

        // An address is one account's at most: Identity checks it before a write, and the database settles two writes
        // that race past the check (Identity's own index on it is not unique; its lookup by address expects one account).
        builder.Entity<IdentityUser<Guid>>().HasIndex(u => u.NormalizedEmail).IsUnique().HasDatabaseName(EmailIndex);

        // A key's last sign-in, held to the key: removing the key removes it.
        builder.Entity<PasskeySignIn>(signIn =>
        {
            signIn.ToTable("passkey_sign_ins");
            signIn.HasKey(x => x.CredentialId);
            signIn.Property(x => x.CredentialId).HasMaxLength(1024);
            signIn.HasOne<IdentityUserPasskey<Guid>>().WithOne().HasForeignKey<PasskeySignIn>(x => x.CredentialId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // The searches of the player lists match substrings, served by trigram indexes; the admin registry searches
        // the accounts' e-mails too (Identity's own index on it is a btree, for exact lookups).
        builder.HasPostgresExtension("pg_trgm");
        builder.Entity<IdentityUser<Guid>>()
            .HasIndex(u => u.NormalizedEmail, EmailSearchIndex)
            .HasDatabaseName(EmailSearchIndex)
            .HasMethod("gin").HasOperators("gin_trgm_ops");

        NameFrameworkTablesInSnakeCase(builder);
    }

    /// <summary>
    /// ASP.NET Identity and OpenIddict name their tables (and Identity three of its indexes) explicitly, and an
    /// explicit name wins over the platform's snake_case convention — which already names their columns and keys.
    /// The tables get the names the convention gives every other one, the indexes its <c>ix_{table}_{columns}</c>.
    /// </summary>
    private static void NameFrameworkTablesInSnakeCase(ModelBuilder builder)
    {
        foreach (var entity in builder.Model.GetEntityTypes())
        {
            if (entity.GetTableName() is not { } table)
            {
                continue;
            }

            if (table.Any(char.IsUpper))
            {
                table = SnakeCase(table);
                entity.SetTableName(table);
            }

            foreach (var index in entity.GetIndexes().Where(i => i.GetDatabaseName()?.Any(char.IsUpper) == true))
            {
                index.SetDatabaseName($"ix_{table}_{string.Join('_', index.Properties.Select(p => p.GetColumnName()))}");
            }
        }
    }

    private static string SnakeCase(string name) =>
        Regex.Replace(name, "(?<=[a-z0-9])(?=[A-Z])", "_").ToLowerInvariant();
}

/// <summary>The indexes OpenIddict's pruning reads by (<see cref="IdentityDbContext"/>).</summary>
public static class TokenPruningIndexes
{
    public const string Tokens = "ix_open_iddict_tokens_creation_date";
    public const string Authorizations = "ix_open_iddict_authorizations_creation_date";
}
