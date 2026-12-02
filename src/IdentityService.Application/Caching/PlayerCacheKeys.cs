using Platform.Shared.Caching;

namespace TurnBasedGame.IdentityService.Application.Caching;

/// <summary>
/// The cache key of a player's public profile: one per player id — its account's, the caller's own profile included.
/// </summary>
public static class PlayerCacheKeys
{
    /// <summary>How long a cached profile stays fresh before TTL expiry (invalidation on write is the primary path).</summary>
    public static readonly TimeSpan Ttl = TimeSpan.FromMinutes(5);

    public static string ById(Guid playerId) => CacheKey.Of("identity", "player", playerId.ToString());
}
