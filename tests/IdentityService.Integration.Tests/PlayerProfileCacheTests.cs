using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;
using Platform.Shared.Caching;
using Platform.Shared.Kernel.Paging;
using Platform.Shared.Kernel.Primitives;
using TurnBasedGame.IdentityService.Application.Abstractions;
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
        repo.PublicReads.Should().Be(1, "the second read must come from the cache");
    }

    [Test]
    public async Task Ban_evicts_the_cached_profile()
    {
        var profile = PlayerProfile.Create(Guid.CreateVersion7(), "Bob");
        var repo = new CountingRepository(profile);
        var cache = new InMemoryPlatformCache();
        var collector = new CacheEvictionCollector(cache);
        var read = new GetPlayerByIdQueryHandler(repo, cache);
        var ban = new BanPlayerCommandHandler(repo, new PlayerAccounts(), collector, NullLogger<BanPlayerCommandHandler>.Instance);

        await read.Handle(new GetPlayerByIdQuery(profile.Id), default);            // caches the profile
        await ban.Handle(new BanPlayerCommand(profile.Id, Guid.CreateVersion7(), "cheating"), default);
        await collector.FlushAsync();                                              // CacheInvalidationBehavior flushes after commit
        await read.Handle(new GetPlayerByIdQuery(profile.Id), default);

        repo.PublicReads.Should().Be(2, "the ban must evict the cached profile so the next read reloads");
    }

    /// <summary>Fake repo that serves one profile and counts the reads players make.</summary>
    private sealed class CountingRepository(PlayerProfile profile) : IPlayerProfileRepository
    {
        public int PublicReads { get; private set; }

        public Task<PlayerProfile?> GetByIdAsync(Guid id, CancellationToken ct = default)
            => Task.FromResult(profile.Id == id ? profile : null);

        public Task<PlayerProfile?> GetPublicByIdAsync(Guid id, CancellationToken ct = default)
        {
            PublicReads++;
            return Task.FromResult(profile.Id == id ? profile : null);
        }

        public Task<PlayerProfile?> GetByUserIdAsync(Guid userId, CancellationToken ct = default)
            => Task.FromResult(profile.UserId == userId ? profile : null);

        public Task<PlayerProfile?> GetByUserIdIncludingDeactivatedAsync(Guid userId, CancellationToken ct = default)
            => Task.FromResult(profile.UserId == userId ? profile : null);

        public Task<PlayerProfile?> GetByIdIncludingDeactivatedAsync(Guid id, CancellationToken ct = default)
            => Task.FromResult(profile.Id == id ? profile : null);

        public Task<PlayerProfile?> GetByUserIdIncludingDeactivatedForUpdateAsync(Guid userId, CancellationToken ct = default)
            => Task.FromResult(profile.UserId == userId ? profile : null);

        public Task AddAsync(PlayerProfile toAdd, CancellationToken ct = default) => Task.CompletedTask;

        public Task<bool> IsDisplayNameTakenAsync(string displayName, Guid? exceptProfileId = null, CancellationToken ct = default)
            => Task.FromResult(false);

        public Task<List<PlayerProfile>> GetPublicByUserIdsAsync(IReadOnlyCollection<Guid> userIds, CancellationToken ct = default)
            => Task.FromResult(userIds.Contains(profile.UserId) ? new List<PlayerProfile> { profile } : []);

        public Task<OffsetPage<AdminPlayerEntry>> GetAdminRegistryAsync(
            OffsetPageRequest page, string? search, PlayerStatus? status, CancellationToken ct = default)
            => Task.FromResult(new OffsetPage<AdminPlayerEntry>([new AdminPlayerEntry(profile, null, false)], 1));

        public Task<CursorPage<PlayerProfile>> GetPickerAsync(CursorPageRequest page, string? search, CancellationToken ct = default)
            => Task.FromResult(new CursorPage<PlayerProfile>([profile], null, false));
    }

    /// <summary>Fake account system in which every account is a plain player — the only question a ban asks it.</summary>
    private sealed class PlayerAccounts : IAccountService
    {
        public Task<AccountRole> GetRoleAsync(Guid userId, CancellationToken ct = default)
            => Task.FromResult(AccountRole.Player);

        public Task<Result<Guid>> RegisterAsync(string email, string password, CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task<Result<string>> GenerateEmailConfirmationTokenAsync(Guid userId, CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task<Result<string>> RenewEmailConfirmationTokenAsync(Guid userId, CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task<UnconfirmedAccount?> FindUnconfirmedAccountAsync(string email, CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task<Result> ConfirmEmailAsync(Guid userId, string token, CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task<Result<Guid>> ValidateLoginAsync(string email, string password, CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task SetAdminAsync(Guid userId, bool isAdmin, CancellationToken ct = default)
            => throw new NotSupportedException();
    }
}
