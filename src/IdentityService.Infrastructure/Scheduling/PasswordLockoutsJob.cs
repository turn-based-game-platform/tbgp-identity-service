using MediatR;
using Quartz;
using TurnBasedGame.IdentityService.Application.Commands.ForgetPasswordLockouts;

namespace TurnBasedGame.IdentityService.Infrastructure.Scheduling;

/// <summary>
/// The scheduler's forgetting of the pairs of an account and a network whose last wrong password is long past, on
/// <c>Scheduler:Jobs:forget-password-lockouts:Cron</c>.
/// </summary>
public sealed class PasswordLockoutsJob(ISender sender) : IJob
{
    /// <summary>The job's name, and its schedule's key under <c>Scheduler:Jobs</c>.</summary>
    public const string Name = "forget-password-lockouts";

    public async ValueTask Execute(IJobExecutionContext context, CancellationToken cancellationToken) =>
        await sender.Send(new ForgetPasswordLockoutsCommand(), cancellationToken);
}
