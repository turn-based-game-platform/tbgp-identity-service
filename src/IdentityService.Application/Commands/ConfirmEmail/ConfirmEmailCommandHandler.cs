using MediatR;
using Platform.Shared.Kernel.Primitives;
using TurnBasedGame.IdentityService.Application.Abstractions;

namespace TurnBasedGame.IdentityService.Application.Commands.ConfirmEmail;

public sealed class ConfirmEmailCommandHandler(IAccountService accountService)
    : IRequestHandler<ConfirmEmailCommand, Result>
{
    public async Task<Result> Handle(ConfirmEmailCommand cmd, CancellationToken ct)
    {
        return await accountService.ConfirmEmailAsync(cmd.UserId, cmd.Token, ct);
    }
}
