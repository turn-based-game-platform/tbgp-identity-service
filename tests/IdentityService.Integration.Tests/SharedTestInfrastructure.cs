using NUnit.Framework;
using Platform.Shared.Testing;

// The fixtures share one database and one Redis, and some read the platform's global state — its one owner, the
// scheduler's triggers: they run one at a time, whatever a fixture may declare.
[assembly: LevelOfParallelism(1)]

namespace TurnBasedGame.IdentityService.Integration.Tests;

/// <summary>
/// One PostgreSQL, one Redis and one object storage for all integration test fixtures, started once per test run. A
/// fixture writes its own accounts, names and ids, and the service's seeding at each start is idempotent, so the fixtures
/// need no cleaning between them; one that tests the platform before anything is seeded starts its own
/// (<see cref="IdentityIntegrationTestBase.OnAnUnseededPlatform"/>).
/// </summary>
[SetUpFixture]
public sealed class SharedTestInfrastructure
{
    private static ServiceTestContainers _containers = null!;

    public static ServiceTestContainers Containers => _containers;

    public static TestObjectStorage ObjectStorage { get; private set; } = null!;

    // One after the other: started at once, Docker's contention made a start flaky.
    [OneTimeSetUp]
    public async Task OneTimeSetUp()
    {
        _containers = await ServiceTestContainers.StartAsync(IdentityIntegrationTestBase.DatabaseName);
        ObjectStorage = await TestObjectStorage.StartAsync();
    }

    [OneTimeTearDown]
    public async Task OneTimeTearDown()
    {
        if (_containers is not null)
        {
            await _containers.DisposeAsync();
        }

        if (ObjectStorage is not null)
        {
            await ObjectStorage.DisposeAsync();
        }
    }
}
