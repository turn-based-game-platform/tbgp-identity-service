using MediatR;
using Quartz;
using TurnBasedGame.IdentityService.Application.Commands.RemoveExpiredEmailReverts;

namespace TurnBasedGame.IdentityService.Infrastructure.Scheduling;

/// <summary>
/// The scheduler's removal of the e-mail changes' ways back past their lifetime, on
/// <c>Scheduler:Jobs:remove-expired-email-reverts:Cron</c>.
/// </summary>
public sealed class EmailRevertsJob(ISender sender) : IJob
{
    /// <summary>The job's name, and its schedule's key under <c>Scheduler:Jobs</c>.</summary>
    public const string Name = "remove-expired-email-reverts";

    public async ValueTask Execute(IJobExecutionContext context, CancellationToken cancellationToken) =>
        await sender.Send(new RemoveExpiredEmailRevertsCommand(), cancellationToken);
}
