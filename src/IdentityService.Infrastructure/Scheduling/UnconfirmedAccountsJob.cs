using MediatR;
using Quartz;
using TurnBasedGame.IdentityService.Application.Commands.RemoveUnconfirmedAccounts;

namespace TurnBasedGame.IdentityService.Infrastructure.Scheduling;

/// <summary>
/// The scheduler's removal of the accounts never confirmed in their lifetime, on <c>Scheduler:Jobs:remove-unconfirmed-accounts:Cron</c>.
/// </summary>
public sealed class UnconfirmedAccountsJob(ISender sender) : IJob
{
    /// <summary>The job's name, and its schedule's key under <c>Scheduler:Jobs</c>.</summary>
    public const string Name = "remove-unconfirmed-accounts";

    public async ValueTask Execute(IJobExecutionContext context, CancellationToken cancellationToken) =>
        await sender.Send(new RemoveUnconfirmedAccountsCommand(), cancellationToken);
}
