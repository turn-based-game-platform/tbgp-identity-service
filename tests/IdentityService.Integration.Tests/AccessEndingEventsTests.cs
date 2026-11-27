using System.Net;
using System.Text.Json;
using FluentAssertions;
using MassTransit.EntityFrameworkCoreIntegration;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using Platform.Shared.Contracts;
using Platform.Shared.Kernel.Serialization;
using Platform.Shared.Testing;
using TurnBasedGame.Contracts.IdentityService;
using TurnBasedGame.IdentityService.Infrastructure.Data;

namespace TurnBasedGame.IdentityService.Integration.Tests;

/// <summary>
/// What takes an account's access away leaves an event naming the account — in the transaction of the change, through
/// the outbox — on which whatever the account is signed in with ends at once (its BFF sessions, its hub connections): a
/// closed account, the closer itself or an admin, and the admin's rights taken. A ban already did so.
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
        (await EventsAsync<AccountDeactivatedEvent>()).Should().ContainSingle(e => e.AccountId == accountId);
    }

    [Test]
    public async Task AnAdminClosingAnAccount_ShouldPublishItsEnd()
    {
        var accountId = await RegisterAndConfirmAsync(CreateClient(), UniqueEmail("closed-by-admin"));
        var adminToken = await RegisterConfirmAndGetTokenAsync(CreateClient(), UniqueEmail("closing-admin"), admin: true);

        var closed = await CreateClient().SendAsync(Bearer(HttpMethod.Post, $"/admin/accounts/{accountId}/deactivate", adminToken));

        closed.StatusCode.Should().Be(HttpStatusCode.OK, await closed.Content.ReadAsStringAsync());
        (await EventsAsync<AccountDeactivatedEvent>()).Should().ContainSingle(e => e.AccountId == accountId);
    }

    [Test]
    public async Task TakingTheAdminsRights_ShouldPublishTheirEnd_AndGivingThemNothing()
    {
        TestLog.Arrange("a player the owner makes an admin");
        var accountId = await RegisterAndConfirmAsync(CreateClient(), UniqueEmail("admin-for-a-while"));
        var ownerToken = await OwnerTokenAsync();
        var owner = CreateClient();
        (await owner.SendAsync(Bearer(HttpMethod.Post, $"/admin/accounts/{accountId}/grant-admin", ownerToken))).StatusCode
            .Should().Be(HttpStatusCode.OK);
        (await EventsAsync<AdminRightsRevokedEvent>()).Should().NotContain(e => e.AccountId == accountId);

        TestLog.Act("the owner takes the rights back");
        var revoked = await owner.SendAsync(Bearer(HttpMethod.Post, $"/admin/accounts/{accountId}/revoke-admin", ownerToken));

        TestLog.Assert("one event naming the account");
        revoked.StatusCode.Should().Be(HttpStatusCode.OK, await revoked.Content.ReadAsStringAsync());
        (await EventsAsync<AdminRightsRevokedEvent>()).Should().ContainSingle(e => e.AccountId == accountId);
    }

    /// <summary>The events of a type as they wait in the outbox (no broker runs here).</summary>
    private async Task<List<TEvent>> EventsAsync<TEvent>()
        where TEvent : IntegrationEvent
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var bodies = await db.Set<OutboxMessage>()
            .Where(m => m.MessageType.Contains(typeof(TEvent).Name))
            .Select(m => m.Body)
            .ToListAsync();

        var options = PlatformJson.CreateDefault();
        return [.. bodies.Select(body => JsonDocument.Parse(body).RootElement.GetProperty("message").Deserialize<TEvent>(options)!)];
    }
}
