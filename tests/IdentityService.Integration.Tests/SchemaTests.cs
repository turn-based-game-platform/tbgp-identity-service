using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using NUnit.Framework;
using TurnBasedGame.IdentityService.Domain.Entities;
using TurnBasedGame.IdentityService.Infrastructure;

namespace TurnBasedGame.IdentityService.Integration.Tests;

/// <summary>
/// The service's own tables have no shadow property but the concurrency token: a shadow property is a column no code
/// sets, and it usually comes from a relationship named by a string that matches no member. Read from the model the
/// migrations are generated from; no database needed. The tables of ASP.NET Identity, OpenIddict and MassTransit are
/// theirs.
/// </summary>
[TestFixture]
public sealed class SchemaTests
{
    private const string ConcurrencyToken = "xmin";

    [Test]
    public void TheServicesTables_ShouldHaveNoShadowProperty_ButTheConcurrencyToken()
    {
        using var context = new IdentityDbContextFactory().CreateDbContext([]);

        var shadows = context.Model.GetEntityTypes()
            .Where(entity => entity.ClrType.Assembly == typeof(PlayerProfile).Assembly)
            .SelectMany(entity => entity.GetProperties()
                .Where(property => property.IsShadowProperty() && property.Name != ConcurrencyToken)
                .Select(property => $"{entity.DisplayName()}.{property.Name}"));

        shadows.Should().BeEmpty();
    }
}
