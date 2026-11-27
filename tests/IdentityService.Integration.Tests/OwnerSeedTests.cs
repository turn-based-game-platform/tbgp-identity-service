using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;
using Platform.Shared.Testing;
using TurnBasedGame.IdentityService.Infrastructure.Auth;

namespace TurnBasedGame.IdentityService.Integration.Tests;

/// <summary>
/// The owner seed's refusals, on a platform that has no owner yet (this fixture configures none): a start that requires
/// an owner and names none, a section naming the owner in part, a nickname outside the rule or another account's,
/// and an address that belongs to an account — never promoted. No case here seeds an owner, so they leave the platform
/// ownerless for one another. The seed that succeeds, once, is the run's owner's
/// (<see cref="IdentityIntegrationTestBase.ConfigureTheRunsOwner"/>), proven by <see cref="OwnerAndAdminsTests"/>.
/// </summary>
[TestFixture]
public sealed class OwnerSeedTests : IdentityIntegrationTestBase
{
    // The first owner's seed needs a platform no owner was ever seeded on: the run's shared database holds one.
    protected override bool OnAnUnseededPlatform => true;

    [Test]
    public async Task WithoutAnOwnerAndWithoutTheSection_WhereAnOwnerIsRequired_ShouldStopTheStart()
    {
        var seed = () => SeedAsync(new OwnerOptions(), ownerRequired: true);

        await seed.Should().ThrowAsync<InvalidOperationException>().WithMessage("*'Owner'*required*");
        (await OwnersAsync()).Should().BeEmpty();
    }

    [Test]
    public async Task WithoutTheSection_WhereNoOwnerIsRequired_ShouldSkipTheSeed()
    {
        await SeedAsync(new OwnerOptions(), ownerRequired: false);

        (await OwnersAsync()).Should().BeEmpty();
    }

    [Test]
    public async Task ASectionNamingTheOwnerInPart_ShouldStopTheStart()
    {
        var seed = () => SeedAsync(new OwnerOptions { Email = UniqueEmail("owner-part") }, ownerRequired: false);

        await seed.Should().ThrowAsync<InvalidOperationException>().WithMessage("*only in part*");
        (await OwnersAsync()).Should().BeEmpty();
    }

    [TestCase("ab", TestName = "AnOwnerNicknameShorterThanTheRule_ShouldStopTheStart")]
    [TestCase("Оwner", TestName = "AnOwnerNicknameOutsideTheAlphabet_ShouldStopTheStart")] // its first letter Cyrillic, on purpose — gitleaks:allow
    public async Task AnOwnerNicknameOutsideTheRule_ShouldStopTheStart(string nickname)
    {
        var seed = () => SeedAsync(Owner(UniqueEmail("owner-name"), nickname), ownerRequired: false);

        await seed.Should().ThrowAsync<InvalidOperationException>().WithMessage("*not a valid nickname*");
        (await OwnersAsync()).Should().BeEmpty();
    }

    [Test]
    public async Task AnOwnerNicknameAnotherAccountHolds_ShouldStopTheStart()
    {
        TestLog.Arrange("a player nicknamed in lower case");
        var nickname = UniqueNickname("taken");
        await RegisterAndConfirmAsync(CreateClient(), UniqueEmail("name-holder"), nickname: nickname);

        TestLog.Act("an owner configured under the same nickname in upper case");
        var seed = () => SeedAsync(Owner(UniqueEmail("owner-taken-name"), nickname.ToUpperInvariant()), ownerRequired: false);

        TestLog.Assert("the start stops — a nickname is one account's whatever its case");
        await seed.Should().ThrowAsync<InvalidOperationException>().WithMessage("*nickname of an existing account*");
        (await OwnersAsync()).Should().BeEmpty();
    }

    [Test]
    public async Task AnOwnerAddressThatBelongsToAnAccount_ShouldStopTheStart_AndPromoteNoOne()
    {
        TestLog.Arrange("a player who registered under the address the owner is configured with");
        var email = UniqueEmail("owner-taken");
        await RegisterAndConfirmAsync(CreateClient(), email);

        TestLog.Act("the seed");
        var seed = () => SeedAsync(Owner(email, UniqueNickname("owner")), ownerRequired: false);

        TestLog.Assert("the start stops, and the player is not the owner");
        await seed.Should().ThrowAsync<InvalidOperationException>().WithMessage("*never promoted*");
        (await OwnersAsync()).Should().BeEmpty();
    }

    private static OwnerOptions Owner(string email, string nickname) =>
        new() { Email = email, Password = "Password123", Nickname = nickname };

    /// <summary>Runs the seed as the service's start runs it, after the migrations.</summary>
    private Task SeedAsync(OwnerOptions owner, bool ownerRequired) =>
        OwnerSeeder.SeedAsync(Factory.Services, owner, ownerRequired, NullLogger.Instance);

    private async Task<IList<IdentityUser<Guid>>> OwnersAsync()
    {
        using var scope = Factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser<Guid>>>();
        return await users.GetUsersInRoleAsync(AccountRoles.Owner);
    }
}
