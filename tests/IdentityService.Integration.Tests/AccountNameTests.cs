using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using Platform.Shared.Testing;
using TurnBasedGame.IdentityService.Infrastructure.Data;

namespace TurnBasedGame.IdentityService.Integration.Tests;

/// <summary>
/// An account's name in the account system is its id — never changing — not a copy of its e-mail address: the sign-in
/// finds the account by its address, and the tokens name the address, so changing the address changes one value. An
/// address is one account's at most, which the database holds when two writes race past Identity's own check.
/// </summary>
[TestFixture]
public sealed class AccountNameTests : IdentityIntegrationTestBase
{
    // The owner's seed names its account too.
    protected override void ConfigureSettings(IWebHostBuilder builder) => ConfigureTheRunsOwner(builder);

    [Test]
    public async Task ARegisteredAccount_ShouldBeNamedByItsId_SignInByItsEmail_AndBeNamedSoInItsTokens()
    {
        TestLog.Arrange("a confirmed player");
        var client = CreateClient();
        var email = UniqueEmail("named");
        var accountId = await RegisterAndConfirmAsync(client, email);

        TestLog.Act("the player signs in by the e-mail address through an app");
        var token = (await CompleteAuthorizationCodeFlowAsync(client, email)).access_token;

        TestLog.Assert("the account's name is its id; the token names the address");
        (await AccountByEmailAsync(email)).UserName.Should().Be(accountId.ToString());
        DecodeJwtPayload(token).GetProperty("name").GetString().Should().Be(email);
    }

    [Test]
    public async Task TheSeededOwner_ShouldBeNamedByItsId()
    {
        _ = await OwnerTokenAsync();

        var owner = await AccountByEmailAsync(OwnerEmail);

        owner.UserName.Should().Be(owner.Id.ToString());
    }

    [Test]
    public async Task AnAddress_ShouldBeOneAccountsAtMost_HeldByTheDatabase()
    {
        TestLog.Arrange("two accounts under one address, past Identity's own check — as two registrations at once would be");
        var first = NewBareAccount("one-address");
        var second = NewBareAccount("one-address-twin");
        second.Email = first.Email;
        second.NormalizedEmail = first.NormalizedEmail;

        TestLog.Act("both are saved");
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        db.Users.AddRange(first, second);
        var save = () => db.SaveChangesAsync();

        TestLog.Assert("the database refuses them by the address's unique index");
        (await save.Should().ThrowAsync<DbUpdateException>())
            .Which.InnerException!.Message.Should().Contain("ix_asp_net_users_normalized_email");
    }

    private async Task<IdentityUser<Guid>> AccountByEmailAsync(string email)
    {
        using var scope = Factory.Services.CreateScope();
        return (await scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser<Guid>>>().FindByEmailAsync(email))!;
    }
}
