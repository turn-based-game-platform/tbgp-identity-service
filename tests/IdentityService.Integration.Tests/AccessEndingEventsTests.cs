using System.Net;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using NUnit.Framework;
using Platform.Shared.Testing;
using TurnBasedGame.Contracts.IdentityService;

namespace TurnBasedGame.IdentityService.Integration.Tests;

/// <summary>
/// What takes an account's access away leaves an event naming the account — in the transaction of the change, through
/// the outbox — on which whatever the account is signed in with ends at once (its BFF sessions, its hub connections): a
/// closed account, the closer itself or an admin, the admin's rights taken, and a changed password. A ban already did so.
/// </summary>
[TestFixture]
public sealed class AccessEndingEventsTests : IdentityIntegrationTestBase
{
    // The owner grants and takes the admin's rights.
    protected override void ConfigureSettings(IWebHostBuilder builder) => ConfigureTheRunsOwner(builder);

    [Test]
    public async Task ClosingOnesOwnAccount_ShouldPublishItsEnd()
    {
        var client = CreateClient();
        var email = UniqueEmail("closes-own");
        var accountId = await RegisterAndConfirmAsync(client, email);
        var token = (await CompleteAuthorizationCodeFlowAsync(client, email)).access_token;

        var closed = await client.SendAsync(Bearer(HttpMethod.Delete, "/accounts/me", token));

        closed.StatusCode.Should().Be(HttpStatusCode.NoContent, await closed.Content.ReadAsStringAsync());
        (await OutboxEventsAsync<AccountDeactivatedEvent>()).Should().ContainSingle(e => e.AccountId == accountId);
    }

    [Test]
    public async Task AnAdminClosingAnAccount_ShouldPublishItsEnd()
    {
        var accountId = await RegisterAndConfirmAsync(CreateClient(), UniqueEmail("closed-by-admin"));
        var adminToken = await RegisterConfirmAndGetTokenAsync(CreateClient(), UniqueEmail("closing-admin"), admin: true);

        var closed = await CreateClient().SendAsync(Bearer(HttpMethod.Post, $"/admin/accounts/{accountId}/deactivate", adminToken));

        closed.StatusCode.Should().Be(HttpStatusCode.NoContent, await closed.Content.ReadAsStringAsync());
        (await OutboxEventsAsync<AccountDeactivatedEvent>()).Should().ContainSingle(e => e.AccountId == accountId);
    }

    [Test]
    public async Task TakingTheAdminsRights_ShouldPublishTheirEnd_AndGivingThemNothing()
    {
        TestLog.Arrange("a player the owner makes an admin");
        var accountId = await RegisterAndConfirmAsync(CreateClient(), UniqueEmail("admin-for-a-while"));
        var ownerToken = await OwnerTokenAsync();
        var owner = CreateClient();
        (await owner.SendAsync(Bearer(HttpMethod.Post, $"/admin/accounts/{accountId}/grant-admin", ownerToken))).StatusCode
            .Should().Be(HttpStatusCode.NoContent);
        (await OutboxEventsAsync<AdminRightsRevokedEvent>()).Should().NotContain(e => e.AccountId == accountId);

        TestLog.Act("the owner takes the rights back");
        var revoked = await owner.SendAsync(Bearer(HttpMethod.Post, $"/admin/accounts/{accountId}/revoke-admin", ownerToken));

        TestLog.Assert("one event naming the account");
        revoked.StatusCode.Should().Be(HttpStatusCode.NoContent, await revoked.Content.ReadAsStringAsync());
        (await OutboxEventsAsync<AdminRightsRevokedEvent>()).Should().ContainSingle(e => e.AccountId == accountId);
    }

    [Test]
    public async Task ChangingThePassword_ShouldPublishThatTheAccountsCredentialsChanged()
    {
        TestLog.Arrange("a player signed in here");
        var client = CreateClient();
        var email = UniqueEmail("changes-password");
        var accountId = await RegisterAndConfirmAsync(client, email);
        (await PostLoginAsync(client, email, Password)).StatusCode.Should().Be(HttpStatusCode.Redirect);

        TestLog.Act("the player changes the password");
        var changed = await ChangePasswordAsync(client, Password, "another-test-passphrase");

        TestLog.Assert("one event naming the account");
        changed.StatusCode.Should().Be(HttpStatusCode.Redirect, await changed.Content.ReadAsStringAsync());
        (await OutboxEventsAsync<AccountCredentialsChangedEvent>()).Should().ContainSingle(e => e.AccountId == accountId);
    }

    [Test]
    public async Task ChangingTheEmail_ShouldPublishThatTheAccountsCredentialsChanged()
    {
        TestLog.Arrange("a player signed in here who asked for a new address");
        var client = CreateClient();
        var email = UniqueEmail("changes-email");
        var accountId = await RegisterAndConfirmAsync(client, email);
        (await PostLoginAsync(client, email, Password)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        var newEmail = UniqueEmail("changed-email");
        (await ChangeEmailAsync(client, newEmail)).StatusCode.Should().Be(HttpStatusCode.Redirect);

        TestLog.Act("the player follows the link to the new address");
        var changed = await ConfirmEmailChangeAsync(client, (await QueuedEmailChangesAsync(newEmail)).Single());

        TestLog.Assert("one event naming the account");
        changed.StatusCode.Should().Be(HttpStatusCode.Redirect, await changed.Content.ReadAsStringAsync());
        (await OutboxEventsAsync<AccountCredentialsChangedEvent>()).Should().ContainSingle(e => e.AccountId == accountId);
    }
}
