namespace TurnBasedGame.IdentityService.Application.Caching;

/// <summary>
/// Type-safe cache keys for player profiles (no magic strings). A profile is read by
/// two dimensions — its own id (<c>GetPlayerById</c>) and the owning user id
/// (<c>GetMyProfile</c>) — so both keys must be evicted whenever the profile changes.
/// </summary>
public static class PlayerCacheKeys
{
    /// <summary>How long a cached profile stays fresh before TTL expiry (invalidation on write is the primary path).</summary>
    public static readonly TimeSpan Ttl = TimeSpan.FromMinutes(5);

    /// <summary>Key for a profile fetched by its own id.</summary>
    public static string ById(Guid profileId) => $"identity:player:{profileId}";

    /// <summary>Key for a profile fetched by its owning user id.</summary>
    public static string ByUser(Guid userId) => $"identity:player:by-user:{userId}";
}
