using FluentAssertions;
using NUnit.Framework;
using Platform.Shared.Testing;
using TurnBasedGame.IdentityService.Domain.Entities;
using TurnBasedGame.IdentityService.Infrastructure;

namespace TurnBasedGame.IdentityService.Integration.Tests;

[TestFixture]
public sealed class SchemaTests
{
    [Test]
    public void TheServicesTables_ShouldHaveNoShadowProperty_ButTheConcurrencyToken()
    {
        using var context = new IdentityDbContextFactory().CreateDbContext([]);

        SchemaChecks.ShadowProperties(context.Model, typeof(PlayerProfile).Assembly).Should().BeEmpty();
    }
}
