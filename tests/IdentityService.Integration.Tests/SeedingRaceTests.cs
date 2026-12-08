using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;
using OpenIddict.Abstractions;
using Platform.Shared.Testing;
using TurnBasedGame.IdentityService.Infrastructure.Auth;

namespace TurnBasedGame.IdentityService.Integration.Tests;

/// <summary>
/// Instances starting together on an empty database seed one at a time: each seed — the apps' clients with their scopes,
/// the roles with the owner — runs in a transaction under a lock of its own, so a start waits for the one before to commit
/// and finds its work done, instead of failing on a unique index. A platform of its own, empty: the run's shared database
/// is seeded.
/// </summary>
[TestFixture]
public sealed class SeedingRaceTests : IdentityIntegrationTestBase
{
    private const int Starts = 4;

    protected override bool OnAnUnseededPlatform => true;

    [Test]
    public async Task StartsSeedingTheClientsTogether_ShouldAllSucceed_EachClientAndScopeMadeOnce()
    {
        TestLog.Arrange("the platform without the apps' clients and their scopes");
        await RemoveClientsAndScopesAsync();

        TestLog.Act($"{Starts} starts seed them at once");
        var seeds = () => Task.WhenAll(Enumerable.Range(0, Starts)
            .Select(_ => OpenIddictClientSeeder.SeedAsync(Factory.Services, NullLogger.Instance)));

        TestLog.Assert("none fails; each client and each scope is there once");
        await seeds.Should().NotThrowAsync();
        using var scope = Factory.Services.CreateScope();
        (await scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>().CountAsync()).Should().Be(2);
        (await scope.ServiceProvider.GetRequiredService<IOpenIddictScopeManager>().CountAsync()).Should().Be(4);
    }

    [Test]
    public async Task StartsSeedingTheOwnerTogether_ShouldAllSucceed_TheRolesAndTheOwnerMadeOnce()
    {
        TestLog.Arrange("the platform without its roles, and an owner configured");
        await RemoveRolesAsync();
        var owner = new OwnerOptions { Email = UniqueEmail("race-owner"), Password = Password, Nickname = UniqueNickname("owner") };

        TestLog.Act($"{Starts} starts seed them at once");
        var seeds = () => Task.WhenAll(Enumerable.Range(0, Starts)
            .Select(_ => OwnerSeeder.SeedAsync(Factory.Services, owner, ownerRequired: true, NullLogger.Instance)));

        TestLog.Assert("none fails; both roles and the one owner are there");
        await seeds.Should().NotThrowAsync();
        using var scope = Factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>().Roles
            .Select(role => role.Name).Should().BeEquivalentTo([AccountRoles.Admin, AccountRoles.Owner]);
        (await scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser<Guid>>>().GetUsersInRoleAsync(AccountRoles.Owner))
            .Should().ContainSingle().Which.Email.Should().Be(owner.Email);
    }

    private async Task RemoveClientsAndScopesAsync()
    {
        using var scope = Factory.Services.CreateScope();
        var clients = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();
        var scopes = scope.ServiceProvider.GetRequiredService<IOpenIddictScopeManager>();
        foreach (var client in await AllAsync(clients.ListAsync()))
        {
            await clients.DeleteAsync(client);
        }

        foreach (var each in await AllAsync(scopes.ListAsync()))
        {
            await scopes.DeleteAsync(each);
        }
    }

    private async Task RemoveRolesAsync()
    {
        using var scope = Factory.Services.CreateScope();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
        foreach (var role in roles.Roles.ToList())
        {
            (await roles.DeleteAsync(role)).Succeeded.Should().BeTrue();
        }
    }

    /// <summary>Every item of a store's listing, read whole before any is removed.</summary>
    private static async Task<List<T>> AllAsync<T>(IAsyncEnumerable<T> items)
    {
        var all = new List<T>();
        await foreach (var item in items)
        {
            all.Add(item);
        }

        return all;
    }
}
