using FluentAssertions;
using NUnit.Framework;
using Platform.Shared.Caching;
using Platform.Shared.Kernel.Paging;
using TurnBasedGame.IdentityService.Application.Commands.BanPlayer;
using TurnBasedGame.IdentityService.Application.Queries.GetPlayerById;
using TurnBasedGame.IdentityService.Domain.Entities;
using TurnBasedGame.IdentityService.Domain.Repositories;

namespace TurnBasedGame.IdentityService.Integration.Tests;

/// <summary>
/// Cache POLICY tests for the player-profile cache, at the handler level with a fake
/// repository and an in-memory cache (no container, no waits). Verifies read-through
/// caching (second read skips the repo) and after-commit eviction (a ban drops the
/// cached entry so the next read hits the repo again).
/// </summary>
[TestFixture]
public sealed class PlayerProfileCacheTests
{
    [Test]
    public async Task GetPlayerById_second_read_is_served_from_cache()
    {
        var profile = PlayerProfile.Create(Guid.CreateVersion7(), "Alice");
        var repo = new CountingRepository(profile);
        var cache = new InMemoryPlatformCache();
        var handler = new GetPlayerByIdQueryHandler(repo, cache);

        var first = await handler.Handle(new GetPlayerByIdQuery(profile.Id), default);
        var second = await handler.Handle(new GetPlayerByIdQuery(profile.Id), default);

        first.Should().NotBeNull();
        second!.DisplayName.Should().Be("Alice");
        repo.GetByIdCalls.Should().Be(1, "the second read must come from the cache");
    }

    [Test]
    public async Task Ban_evicts_the_cached_profile()
    {
        var profile = PlayerProfile.Create(Guid.CreateVersion7(), "Bob");
        var repo = new CountingRepository(profile);
        var cache = new InMemoryPlatformCache();
        var collector = new CacheEvictionCollector(cache);
        var read = new GetPlayerByIdQueryHandler(repo, cache);
        var ban = new BanPlayerCommandHandler(repo, collector);

        await read.Handle(new GetPlayerByIdQuery(profile.Id), default);            // caches the profile
        await ban.Handle(new BanPlayerCommand(profile.Id, Guid.CreateVersion7(), "cheating"), default);
        await collector.FlushAsync();                                              // CacheInvalidationBehavior flushes after commit

        // Measure only the final read: with eviction it misses the cache and reloads (delta 1);
        // without eviction it would be served from cache (delta 0). (The ban handler also reads
        // the profile to mutate it, so an absolute call count would conflate the two.)
        var before = repo.GetByIdCalls;
        await read.Handle(new GetPlayerByIdQuery(profile.Id), default);

        (repo.GetByIdCalls - before).Should().Be(1, "the ban must evict the cached profile so the next read reloads");
    }

    /// <summary>Fake repo that serves one profile and counts reads.</summary>
    private sealed class CountingRepository(PlayerProfile profile) : IPlayerProfileRepository
    {
        public int GetByIdCalls { get; private set; }

        public Task<PlayerProfile?> GetByIdAsync(Guid id, CancellationToken ct = default)
        {
            GetByIdCalls++;
            return Task.FromResult(profile.Id == id ? profile : null);
        }

        public Task<PlayerProfile?> GetByUserIdAsync(Guid userId, CancellationToken ct = default)
            => Task.FromResult(profile.UserId == userId ? profile : null);

        public Task<PlayerProfile?> GetByUserIdIncludingDeactivatedAsync(Guid userId, CancellationToken ct = default)
            => Task.FromResult(profile.UserId == userId ? profile : null);

        public Task<PlayerProfile?> GetByIdIncludingDeactivatedAsync(Guid id, CancellationToken ct = default)
            => Task.FromResult(profile.Id == id ? profile : null);

        public Task AddAsync(PlayerProfile toAdd, CancellationToken ct = default) => Task.CompletedTask;

        public Task<List<PlayerProfile>> GetByUserIdsAsync(IReadOnlyCollection<Guid> userIds, CancellationToken ct = default)
            => Task.FromResult(userIds.Contains(profile.UserId) ? new List<PlayerProfile> { profile } : []);

        public Task<OffsetPage<AdminPlayerEntry>> GetAdminRegistryAsync(
            OffsetPageRequest page, string? search, PlayerStatus? status, CancellationToken ct = default)
            => Task.FromResult(new OffsetPage<AdminPlayerEntry>([new AdminPlayerEntry(profile, null)], 1));

        public Task<CursorPage<PlayerProfile>> GetPickerAsync(CursorPageRequest page, string? search, CancellationToken ct = default)
            => Task.FromResult(new CursorPage<PlayerProfile>([profile], null, false));
    }
}
