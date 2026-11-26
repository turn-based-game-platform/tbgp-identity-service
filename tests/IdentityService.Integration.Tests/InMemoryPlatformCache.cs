using System.Collections.Concurrent;
using Platform.Shared.Caching;

namespace TurnBasedGame.IdentityService.Integration.Tests;

/// <summary>
/// In-memory <see cref="IPlatformCache"/> test double — exercises cache POLICY (hit/miss,
/// eviction) without a real Redis. The real Redis behaviour is covered once in
/// platform-libs, so service-level tests must not re-prove it.
/// </summary>
internal sealed class InMemoryPlatformCache : IPlatformCache
{
    private readonly ConcurrentDictionary<string, object?> _store = new();

    public Task<T?> GetAsync<T>(string key, CancellationToken ct = default)
        => Task.FromResult(_store.TryGetValue(key, out var value) && value is T typed ? typed : default);

    public Task SetAsync<T>(string key, T value, TimeSpan? ttl = null, CancellationToken ct = default)
    {
        _store[key] = value;
        return Task.CompletedTask;
    }

    public async Task<T> GetOrSetAsync<T>(
        string key, Func<CancellationToken, Task<T>> factory, TimeSpan? ttl = null, CancellationToken ct = default)
        where T : class?
    {
        if (_store.TryGetValue(key, out var existing) && existing is T typed)
        {
            return typed;
        }

        var value = await factory(ct);
        _store[key] = value;
        return value;
    }

    public Task RemoveAsync(string key, CancellationToken ct = default)
    {
        _store.TryRemove(key, out _);
        return Task.CompletedTask;
    }
}
