using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace TurnBasedGame.IdentityService.Integration.Tests;

/// <summary>
/// Once armed, holds the first request that writes an account (an update of the accounts' table) until a second one has
/// come to its own write too, or a while: both have then passed every check before either writes, as two posts of one
/// form at once can. A request that waits before its checks (on a lock the first holds) never comes, and the first goes on
/// alone.
/// </summary>
internal sealed class AccountWritesAtOnce : DbCommandInterceptor
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(2);

    private TaskCompletionSource _bothCame = new(TaskCreationOptions.RunContinuationsAsynchronously);

    // Past two, nothing waits: unarmed, every write goes on at once.
    private int _came = 2;

    public void Arm()
    {
        _bothCame = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Interlocked.Exchange(ref _came, 0);
    }

    public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
    {
        await PassAsync(command);
        return result;
    }

    public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        await PassAsync(command);
        return result;
    }

    private async Task PassAsync(DbCommand command)
    {
        if (!command.CommandText.Contains("UPDATE asp_net_users", StringComparison.Ordinal))
        {
            return;
        }

        switch (Interlocked.Increment(ref _came))
        {
            case 1:
                await Task.WhenAny(_bothCame.Task, Task.Delay(Patience));
                break;
            case 2:
                _bothCame.TrySetResult();
                break;
        }
    }
}
