using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OpenIddict.Abstractions;

namespace TurnBasedGame.IdentityService.Infrastructure.Auth;

/// <summary>
/// Clears what OpenIddict keeps in the database once it can no longer be used: the token and authorization entries that
/// are expired, revoked or redeemed and were created more than <see cref="Retention"/> ago. OpenIddict writes an entry
/// for every token it issues and never deletes one itself, so without this the tables only grow (F73). Runs at startup,
/// then daily.
/// </summary>
public sealed class TokenPruning(IServiceScopeFactory scopes, ILogger<TokenPruning> logger) : BackgroundService
{
    private static readonly TimeSpan Period = TimeSpan.FromDays(1);

    /// <summary>How long an unusable entry is kept — OpenIddict's own default, time enough to look into a token.</summary>
    public static readonly TimeSpan Retention = TimeSpan.FromDays(14);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Period);
        do
        {
            try
            {
                await PruneAsync(DateTimeOffset.UtcNow - Retention, stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // A failed run (the database away for a moment) must not stop the service; the next run catches up.
                logger.LogWarning(ex, "Pruning the OpenIddict tokens and authorizations failed; the next run retries");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    /// <summary>Removes the unusable entries created before <paramref name="threshold"/>; returns how many of each went.</summary>
    public async Task<(long Tokens, long Authorizations)> PruneAsync(DateTimeOffset threshold, CancellationToken ct = default)
    {
        using var scope = scopes.CreateScope();
        var tokens = await scope.ServiceProvider.GetRequiredService<IOpenIddictTokenManager>().PruneAsync(threshold, ct);
        var authorizations = await scope.ServiceProvider.GetRequiredService<IOpenIddictAuthorizationManager>().PruneAsync(threshold, ct);
        if (tokens + authorizations > 0)
        {
            logger.LogInformation("Pruned {Tokens} tokens and {Authorizations} authorizations created before {Threshold}",
                tokens, authorizations, threshold);
        }

        return (tokens, authorizations);
    }
}
