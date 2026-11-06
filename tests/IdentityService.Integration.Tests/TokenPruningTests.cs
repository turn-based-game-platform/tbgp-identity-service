using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using OpenIddict.Abstractions;
using OpenIddict.Quartz;
using Platform.Shared.Testing;
using Quartz;

namespace TurnBasedGame.IdentityService.Integration.Tests;

/// <summary>
/// OpenIddict keeps an entry for every token it issues and never deletes one itself (F73): its Quartz job, run by the
/// platform scheduler in this service, removes the entries that can no longer be used and are older than 14 days, and
/// keeps the live ones.
/// </summary>
[TestFixture]
public sealed class TokenPruningTests : IdentityIntegrationTestBase
{
    [Test]
    public async Task ThePruningJob_ShouldRemoveAnOldExpiredEntry_AndKeepALiveOne()
    {
        TestLog.Arrange("a refresh token issued a month ago and expired since, and one issued now");
        var now = DateTimeOffset.UtcNow;
        var expired = await CreateTokenAsync(created: now.AddDays(-30), expires: now.AddDays(-29));
        var live = await CreateTokenAsync(created: now, expires: now.AddDays(1));

        TestLog.Act("the scheduler runs OpenIddict's pruning job now");
        var scheduler = await Factory.Services.GetRequiredService<ISchedulerFactory>().GetScheduler();
        await scheduler.TriggerJob(OpenIddictQuartzJob.Identity);

        TestLog.Assert("the expired entry is gone, the live one stays");
        (await Eventually.TrueAsync(async () => await FindTokenAsync(expired) is null))
            .Should().BeTrue("the pruning job removes an unusable entry older than 14 days");
        (await FindTokenAsync(live)).Should().NotBeNull();
    }

    [Test]
    public async Task ThePruningJob_ShouldRunEveryHour()
    {
        // OpenIddict schedules its job itself; the documents of this service say how often — this keeps them honest.
        var scheduler = await Factory.Services.GetRequiredService<ISchedulerFactory>().GetScheduler();

        // The recurring trigger — not a one-off a test may have fired with TriggerJob.
        var trigger = (await scheduler.GetTriggersOfJob(OpenIddictQuartzJob.Identity))
            .Should().ContainSingle(t => t.NextFireTimeUtc != null).Which;

        trigger.Should().BeAssignableTo<ISimpleTrigger>().Which.RepeatInterval.Should().Be(TimeSpan.FromHours(1));
    }

    private async Task<string> CreateTokenAsync(DateTimeOffset created, DateTimeOffset expires)
    {
        using var scope = Factory.Services.CreateScope();
        var tokens = scope.ServiceProvider.GetRequiredService<IOpenIddictTokenManager>();
        var token = await tokens.CreateAsync(new OpenIddictTokenDescriptor
        {
            CreationDate = created,
            ExpirationDate = expires,
            Status = OpenIddictConstants.Statuses.Valid,
            Subject = Guid.NewGuid().ToString(),
            Type = OpenIddictConstants.TokenTypeHints.RefreshToken
        });
        return (await tokens.GetIdAsync(token))!;
    }

    private async Task<object?> FindTokenAsync(string id)
    {
        // A scope of its own: the token manager caches the entries it has read.
        using var scope = Factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IOpenIddictTokenManager>().FindByIdAsync(id);
    }
}
