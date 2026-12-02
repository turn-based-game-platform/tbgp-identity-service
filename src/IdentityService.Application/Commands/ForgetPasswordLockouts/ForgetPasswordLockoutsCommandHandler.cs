using MediatR;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Platform.Shared.Kernel.Primitives;
using TurnBasedGame.IdentityService.Application.Auth;
using TurnBasedGame.IdentityService.Application.Logging;
using TurnBasedGame.IdentityService.Domain.Repositories;

namespace TurnBasedGame.IdentityService.Application.Commands.ForgetPasswordLockouts;

public sealed class ForgetPasswordLockoutsCommandHandler(
    IPasswordLockoutRepository lockouts,
    IOptions<AuthOptions> options,
    TimeProvider clock,
    ILogger<ForgetPasswordLockoutsCommandHandler> logger)
    : IRequestHandler<ForgetPasswordLockoutsCommand, Result<int>>
{
    public async Task<Result<int>> Handle(ForgetPasswordLockoutsCommand cmd, CancellationToken ct)
    {
        var forgotten = await lockouts.ForgetAsync(clock.GetUtcNow().UtcDateTime - options.Value.Lockout.ForgetAfter, ct);
        if (forgotten > 0)
        {
            AccountLog.PasswordLockoutsForgotten(logger, forgotten);
        }

        return Result<int>.Success(forgotten);
    }
}
