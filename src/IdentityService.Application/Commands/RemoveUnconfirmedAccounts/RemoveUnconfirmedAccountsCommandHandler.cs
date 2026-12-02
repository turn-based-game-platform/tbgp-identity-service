using MediatR;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Platform.Shared.Kernel.Primitives;
using TurnBasedGame.IdentityService.Application.Auth;
using TurnBasedGame.IdentityService.Application.Logging;
using TurnBasedGame.IdentityService.Domain.Repositories;

namespace TurnBasedGame.IdentityService.Application.Commands.RemoveUnconfirmedAccounts;

public sealed class RemoveUnconfirmedAccountsCommandHandler(
    IPlayerProfileRepository repository,
    IOptions<AuthOptions> options,
    TimeProvider clock,
    ILogger<RemoveUnconfirmedAccountsCommandHandler> logger)
    : IRequestHandler<RemoveUnconfirmedAccountsCommand, Result<int>>
{
    public async Task<Result<int>> Handle(RemoveUnconfirmedAccountsCommand cmd, CancellationToken ct)
    {
        var registeredBefore = clock.GetUtcNow().UtcDateTime - options.Value.UnconfirmedAccountLifetime;
        var removed = await repository.RemoveUnconfirmedAsync(registeredBefore, ct);
        if (removed > 0)
        {
            AccountLog.UnconfirmedAccountsRemoved(logger, removed);
        }

        return Result<int>.Success(removed);
    }
}
