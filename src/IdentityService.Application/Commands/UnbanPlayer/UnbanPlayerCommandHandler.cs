using MediatR;
using Platform.Shared.Kernel.Primitives;
using TurnBasedGame.IdentityService.Domain.Errors;
using TurnBasedGame.IdentityService.Domain.Repositories;

namespace TurnBasedGame.IdentityService.Application.Commands.UnbanPlayer;

public sealed class UnbanPlayerCommandHandler(IPlayerProfileRepository repository)
    : IRequestHandler<UnbanPlayerCommand, Result>
{
    public async Task<Result> Handle(UnbanPlayerCommand cmd, CancellationToken ct)
    {
        var profile = await repository.GetByIdAsync(cmd.PlayerId, ct).ConfigureAwait(false);
        if (profile is null)
            return DomainErrors.PlayerProfile.NotFound(cmd.PlayerId);

        return profile.Unban();
    }
}
