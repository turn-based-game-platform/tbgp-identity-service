using Platform.Shared.Caching;
using TurnBasedGame.IdentityService.Application.Dto;
using TurnBasedGame.IdentityService.Domain.Repositories;

namespace TurnBasedGame.IdentityService.Application.Caching;

/// <summary>
/// A player as players see them, read through the cache under the profile's one key — the profile and its avatar's
/// version alike. A profile players cannot see is not cached, so an account confirming its e-mail is seen at once.
/// </summary>
public static class PublicProfiles
{
    /// <summary>The player <paramref name="playerId"/> as players see them, or null when players do not see one.</summary>
    public static Task<PlayerProfileDto?> ReadAsync(
        IPlatformCache cache, IPlayerProfileRepository repository, Guid playerId, CancellationToken ct) =>
        cache.GetOrSetAsync<PlayerProfileDto?>(
            PlayerCacheKeys.ById(playerId),
            async token => await repository.GetPublicByIdAsync(playerId, token) is { } found
                ? PlayerProfileDto.FromEntity(found)
                : null,
            PlayerCacheKeys.Ttl,
            ct);
}
