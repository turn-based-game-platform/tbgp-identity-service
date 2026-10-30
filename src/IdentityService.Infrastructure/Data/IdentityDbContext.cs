using System.Text.RegularExpressions;
using MassTransit;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using TurnBasedGame.IdentityService.Domain.Entities;

namespace TurnBasedGame.IdentityService.Infrastructure.Data;

/// <summary>
/// Identity + OpenIddict + product data context. Hosts ASP.NET Core Identity users/roles
/// (the account system behind <see cref="PlayerProfile.UserId"/>) alongside the product
/// <see cref="PlayerProfile"/> aggregate and the MassTransit transactional outbox.
/// </summary>
public sealed class IdentityDbContext : IdentityDbContext<IdentityUser<Guid>, IdentityRole<Guid>, Guid>
{
    public DbSet<PlayerProfile> PlayerProfiles => Set<PlayerProfile>();

    public IdentityDbContext(DbContextOptions<IdentityDbContext> options) : base(options) { }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.ApplyConfigurationsFromAssembly(typeof(IdentityDbContext).Assembly);
        builder.AddTransactionalOutboxEntities();

        // OpenIddict applications/authorizations/scopes/tokens tables.
        builder.UseOpenIddict<Guid>();

        // The searches of the player lists match substrings, served by trigram indexes; the admin registry searches
        // the accounts' e-mails too (Identity's own index on it is a btree, for exact lookups).
        builder.HasPostgresExtension("pg_trgm");
        builder.Entity<IdentityUser<Guid>>()
            .HasIndex(u => u.NormalizedEmail, "ix_asp_net_users_normalized_email_trgm")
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
