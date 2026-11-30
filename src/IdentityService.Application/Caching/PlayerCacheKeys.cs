using Platform.Shared.Caching;

namespace TurnBasedGame.IdentityService.Application.Caching;

/// <summary>
/// Type-safe cache keys for player profiles (no magic strings), built on the platform <see cref="CacheKey"/> convention.
/// A profile is read by one id — its account's, the caller's own included — so one key holds it.
/// </summary>
public static class PlayerCacheKeys
{
    /// <summary>How long a cached profile stays fresh before TTL expiry (invalidation on write is the primary path).</summary>
    public static readonly TimeSpan Ttl = TimeSpan.FromMinutes(5);

    /// <summary>Key for a player's public profile.</summary>
    public static string ById(Guid playerId) => CacheKey.Of("identity", "player", playerId.ToString());
}
