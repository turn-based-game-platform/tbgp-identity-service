using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using NUnit.Framework;
using Platform.Shared.Caching;
using Platform.Shared.Infrastructure.Persistence;
using Platform.Shared.Kernel.Serialization;
using Platform.Shared.Messaging;
using Platform.Shared.Web;

namespace TurnBasedGame.IdentityService.Integration.Tests;

/// <summary>
/// Readiness checks the service's own dependencies — the database, Redis (a cache here), the bus and the age of
/// the outbox — and is anonymous. The harness runs no broker, so the bus is reported degraded and the service is
/// still ready: the broker is a soft dependency. Readiness under real outages is proven once, in the platform
/// libraries.
/// </summary>
[TestFixture]
public sealed class ReadinessTests : IdentityIntegrationTestBase
{
    [Test]
    public async Task Ready_ShouldCheckItsOwnDependencies_AndStayReadyWithoutTheBroker()
    {
        var response = await CreateClient().GetAsync("/ready");

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var report = await response.Content.ReadFromJsonAsync<ReadinessReport>(PlatformJson.CreateDefault());
        report!.Checks.Should().HaveCount(4);
        report.Checks.Should().ContainSingle(c => c.Name == DatabaseReadinessCheckExtensions.Name)
            .Which.Status.Should().Be(ReadinessCheckStatus.Healthy);
        report.Checks.Should().ContainSingle(c => c.Name == RedisReadinessCheck.Name)
            .Which.Status.Should().Be(ReadinessCheckStatus.Healthy);
        report.Checks.Should().ContainSingle(c => c.Name.StartsWith("masstransit", StringComparison.Ordinal),
            "the bus is checked too — degraded here, with no broker running");
        report.Checks.Should().ContainSingle(c => c.Name == OutboxReadinessOptions.CheckName,
            "a publisher reports how long its oldest undelivered event has waited");
    }

    [Test]
    public void Redis_ShouldBeOnlyACache_SoItsOutageLeavesTheServiceReady()
    {
        // The profile reads fall back to the database while Redis is down (proven in the platform libraries), so a
        // Redis outage degrades this service instead of taking it out of rotation.
        var registrations = Factory.Services.GetRequiredService<IOptions<HealthCheckServiceOptions>>().Value.Registrations;

        registrations.Should().ContainSingle(r => r.Name == RedisReadinessCheck.Name)
            .Which.FailureStatus.Should().Be(HealthStatus.Degraded);
    }
}
