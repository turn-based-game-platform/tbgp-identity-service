using Platform.Shared.Caching;

namespace TurnBasedGame.IdentityService.Application.Caching;

/// <summary>
/// Type-safe cache keys for player profiles (no magic strings), built on the platform
/// <see cref="CacheKey"/> convention → <c>tbgp:identity:player:…</c>. A profile is read by
/// two dimensions — its own id (<c>GetPlayerById</c>) and the owning user id
/// (<c>GetMyProfile</c>) — so both keys must be evicted whenever the profile changes.
/// </summary>
public static class PlayerCacheKeys
{
    /// <summary>How long a cached profile stays fresh before TTL expiry (invalidation on write is the primary path).</summary>
    public static readonly TimeSpan Ttl = TimeSpan.FromMinutes(5);

    /// <summary>Key for a profile fetched by its own id → <c>tbgp:identity:player:{id}</c>.</summary>
    public static string ById(Guid profileId) => CacheKey.Of("identity", "player", profileId.ToString());

    /// <summary>Key for a profile fetched by its owning user id → <c>tbgp:identity:player:by-user:{userId}</c>.</summary>
    public static string ByUser(Guid userId) => CacheKey.Of("identity", "player", "by-user", userId.ToString());
}
