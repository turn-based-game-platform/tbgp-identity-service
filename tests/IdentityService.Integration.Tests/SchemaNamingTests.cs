using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using NUnit.Framework;
using Platform.Shared.Testing;
using TurnBasedGame.IdentityService.Infrastructure;

namespace TurnBasedGame.IdentityService.Integration.Tests;

/// <summary>
/// The schema follows the PostgreSQL convention, snake_case, to the last name — the tables of ASP.NET Identity and
/// OpenIddict included, which name theirs explicitly where the platform convention does not reach. Read from the
/// model the migrations are generated from; no database needed.
/// </summary>
[TestFixture]
public sealed class SchemaNamingTests
{
    [Test]
    public void EveryTableColumnKeyAndIndex_ShouldBeNamedInSnakeCase()
    {
        using var context = new IdentityDbContextFactory().CreateDbContext([]);

        var names = context.Model.GetEntityTypes().SelectMany(NamesOf).ToList();

        names.Should().Contain(["asp_net_users", "open_iddict_tokens", "player_profiles", "outbox_message"]);
        names.Where(name => name.Any(char.IsUpper)).ShouldBeNone();
    }

    private static IEnumerable<string> NamesOf(IEntityType entity)
    {
        var table = StoreObjectIdentifier.Table(entity.GetTableName()!, entity.GetSchema());
        return new[] { entity.GetTableName() }
            .Concat(entity.GetProperties().Select(p => p.GetColumnName(table)))
            .Concat(entity.GetKeys().Select(k => k.GetName()))
            .Concat(entity.GetForeignKeys().Select(fk => fk.GetConstraintName()))
            .Concat(entity.GetIndexes().Select(i => i.GetDatabaseName()))
            .OfType<string>();
    }
}
