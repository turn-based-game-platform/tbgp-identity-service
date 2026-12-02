using MediatR;
using Microsoft.Extensions.Logging;
using Platform.Shared.Kernel.Primitives;
using TurnBasedGame.IdentityService.Application.Logging;
using TurnBasedGame.IdentityService.Domain.Repositories;

namespace TurnBasedGame.IdentityService.Application.Commands.RemoveExpiredEmailReverts;

public sealed class RemoveExpiredEmailRevertsCommandHandler(
    IEmailChangeRevertRepository reverts,
    TimeProvider clock,
    ILogger<RemoveExpiredEmailRevertsCommandHandler> logger)
    : IRequestHandler<RemoveExpiredEmailRevertsCommand, Result<int>>
{
    public async Task<Result<int>> Handle(RemoveExpiredEmailRevertsCommand cmd, CancellationToken ct)
    {
        var removed = await reverts.RemoveExpiredAsync(clock.GetUtcNow().UtcDateTime, ct);
        if (removed > 0)
        {
            AccountLog.EmailRevertsRemoved(logger, removed);
        }

        return Result<int>.Success(removed);
    }
}
