using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;
using Platform.Shared.Caching;
using Platform.Shared.Kernel.Paging;
using Platform.Shared.Kernel.Primitives;
using TurnBasedGame.IdentityService.Application.Abstractions;
using TurnBasedGame.IdentityService.Application.Caching;
using TurnBasedGame.IdentityService.Application.Commands.BanPlayer;
using TurnBasedGame.IdentityService.Application.Queries.GetPlayerById;
using TurnBasedGame.IdentityService.Domain.Entities;
using TurnBasedGame.IdentityService.Domain.Errors;
using TurnBasedGame.IdentityService.Domain.Repositories;

namespace TurnBasedGame.IdentityService.Integration.Tests;

/// <summary>
/// Cache POLICY tests for the player-profile cache, at the handler level with a fake repository and the service's own
/// cache on the test run's Redis. Verifies read-through caching by the profile's one key (the caller's own profile is
/// read by the same id), that a missing profile is not cached, that a profile a write replaced while it was read is not
/// put back, and after-commit eviction (a ban drops the cached entry so the next read hits the repository again).
/// </summary>
[TestFixture]
public sealed class PlayerProfileCacheTests : IdentityIntegrationTestBase
{
    private IPlatformCache Cache => Factory.Services.GetRequiredService<IPlatformCache>();

    private static PlayerProfile NewProfile(string nickname) => PlayerProfile.Create(Guid.CreateVersion7(), nickname, DateTime.UtcNow);

    [Test]
    public async Task GetPlayerById_second_read_is_served_from_cache()
    {
        var profile = NewProfile("Alice");
        var repo = new CountingRepository(profile);
        var handler = new GetPlayerByIdQueryHandler(repo, Cache);

        var first = await handler.Handle(new GetPlayerByIdQuery(profile.Id), default);
        var second = await handler.Handle(new GetPlayerByIdQuery(profile.Id), default);

        first.IsSuccess.Should().BeTrue();
        second.Value.Nickname.Should().Be("Alice");
        repo.Reads.Should().Be(1, "the second read must come from the cache");
    }

    [Test]
    public async Task A_missing_profile_is_not_cached()
    {
        var repo = new CountingRepository(NewProfile("Dave"));
        var handler = new GetPlayerByIdQueryHandler(repo, Cache);
        var missing = Guid.CreateVersion7();

        await handler.Handle(new GetPlayerByIdQuery(missing), default);
        var again = await handler.Handle(new GetPlayerByIdQuery(missing), default);

        again.Errors.Should().ContainSingle().Which.Code.Should().Be(DomainErrors.PlayerProfile.NotFoundCode);
        repo.Reads.Should().Be(2, "a profile the database does not have — an account not confirmed yet — is asked for again");
    }

    [Test]
    public async Task GetPlayerById_does_not_cache_a_profile_a_write_replaced_while_it_was_read()
    {
        var profile = NewProfile("Erin");
        var key = PlayerCacheKeys.ById(profile.Id);
        var repo = new CountingRepository(profile) { DuringRead = () => Cache.RemoveAsync(key) };
        var handler = new GetPlayerByIdQueryHandler(repo, Cache);

        await handler.Handle(new GetPlayerByIdQuery(profile.Id), default);  // a write's eviction lands mid-read
        repo.DuringRead = null;
        await handler.Handle(new GetPlayerByIdQuery(profile.Id), default);

        repo.Reads.Should().Be(2, "the profile read before the write committed is stale and must not be served from the cache");
    }

    [Test]
    public async Task Ban_evicts_the_cached_profile()
    {
        var profile = NewProfile("Bob");
        var repo = new CountingRepository(profile);
        var collector = new CacheEvictionCollector(Cache);
        var read = new GetPlayerByIdQueryHandler(repo, Cache);
        var ban = new BanPlayerCommandHandler(
            repo, new PlayerAccounts(), collector, TimeProvider.System, NullLogger<BanPlayerCommandHandler>.Instance);

        await read.Handle(new GetPlayerByIdQuery(profile.Id), default);            // caches the profile
        await ban.Handle(new BanPlayerCommand(profile.Id, Guid.CreateVersion7(), "cheating"), default);
        await collector.FlushAsync();                                              // CacheInvalidationBehavior flushes after commit
        await read.Handle(new GetPlayerByIdQuery(profile.Id), default);

        repo.Reads.Should().Be(2, "the ban must evict the cached profile so the next read reloads");
    }

    /// <summary>
    /// Fake repo that serves one profile and counts the reads the query makes; <see cref="DuringRead"/> runs inside such
    /// a read, as a write committing meanwhile would.
    /// </summary>
    private sealed class CountingRepository(PlayerProfile profile) : IPlayerProfileRepository
    {
        public int Reads { get; private set; }

        public Func<Task>? DuringRead { get; set; }

        public Task<PlayerProfile?> GetByIdAsync(Guid id, CancellationToken ct = default)
            => Task.FromResult(profile.Id == id ? profile : null);

        public Task<PlayerProfile?> GetPublicByIdAsync(Guid id, CancellationToken ct = default)
            => CountedReadAsync(profile.Id == id);

        private async Task<PlayerProfile?> CountedReadAsync(bool found)
        {
            Reads++;
            if (DuringRead is not null)
            {
                await DuringRead();
            }

            return found ? profile : null;
        }

        public Task<PlayerProfile?> GetByIdIncludingDeactivatedAsync(Guid id, CancellationToken ct = default)
            => Task.FromResult(profile.Id == id ? profile : null);

        public Task<PlayerProfile?> GetForSignInAsync(Guid id, CancellationToken ct = default)
            => Task.FromResult(profile.Id == id ? profile : null);

        public Task AddAsync(PlayerProfile toAdd, CancellationToken ct = default) => Task.CompletedTask;

        public Task<bool> IsNicknameTakenAsync(string nickname, Guid? exceptId = null, CancellationToken ct = default)
            => Task.FromResult(false);

        public Task HoldNicknameAsync(string nickname, CancellationToken ct = default) => Task.CompletedTask;

        public Task HoldAvatarAsync(Guid playerId, CancellationToken ct = default) => Task.CompletedTask;

        public Task HoldCredentialsAsync(Guid accountId, CancellationToken ct = default) => Task.CompletedTask;

        public Task<int> RemoveUnconfirmedAsync(DateTime registeredBeforeUtc, CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task<List<PlayerProfile>> GetPublicByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default)
            => Task.FromResult(ids.Contains(profile.Id) ? new List<PlayerProfile> { profile } : []);

        public Task<OffsetPage<AccountEntry>> GetAccountRegistryAsync(
            OffsetPageRequest page, string? search, PlayerStatus? status, CancellationToken ct = default)
            => Task.FromResult(new OffsetPage<AccountEntry>([new AccountEntry(profile, null, false)], 1));

        public Task<CursorPage<PlayerProfile>> GetPickerAsync(CursorPageRequest page, string? search, CancellationToken ct = default)
            => Task.FromResult(new CursorPage<PlayerProfile>([profile], null, false));
    }

    /// <summary>Fake account system in which every account is a plain player — the only question a ban asks it.</summary>
    private sealed class PlayerAccounts : IAccountService
    {
        public Task<AccountRole> GetRoleAsync(Guid userId, CancellationToken ct = default)
            => Task.FromResult(AccountRole.Player);

        public Task<Result<Registration>> RegisterAsync(string email, string password, CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task<Result<string>> GenerateEmailConfirmationTokenAsync(Guid userId, CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task<Result<string>> RenewEmailConfirmationTokenAsync(Guid userId, CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task<UnconfirmedAccount?> FindUnconfirmedAccountAsync(string email, CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task<Result> ConfirmEmailAsync(Guid userId, string token, CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task<Result<Guid>> ValidateLoginAsync(string email, string password, string network, CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task SetAdminAsync(Guid userId, bool isAdmin, CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task<RegisteredAccount?> FindAccountAsync(string email, CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task<string> GeneratePasswordResetTokenAsync(Guid userId, CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task<bool> IsPasswordResetTokenValidAsync(Guid userId, string token, CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task<Result> ResetPasswordAsync(Guid userId, string token, string newPassword, CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task<string> GetEmailAsync(Guid userId, CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task<Result> ChangePasswordAsync(
            Guid userId, string currentPassword, string newPassword, string network, CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task<Result> CheckPasswordAsync(Guid userId, string password, string network, CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task<string> GenerateEmailChangeTokenAsync(Guid userId, string newEmail, CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task<bool> IsEmailChangeTokenValidAsync(Guid userId, string newEmail, string token, CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task<Result> ChangeEmailAsync(Guid userId, string newEmail, string token, CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task RecoverAsync(Guid userId, string newEmail, CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task<Result> RevertEmailAsync(
            Guid userId, string previousEmail, string newPassword, IReadOnlyCollection<string> keptPasskeyIds, CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task RevokeTokensAsync(Guid userId, CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task EndSignInsAsync(Guid userId, CancellationToken ct = default) => Task.CompletedTask;
    }
}
