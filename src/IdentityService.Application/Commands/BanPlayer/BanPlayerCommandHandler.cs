using MediatR;
using Platform.Shared.Kernel.Primitives;
using TurnBasedGame.IdentityService.Domain.Errors;
using TurnBasedGame.IdentityService.Domain.Repositories;

namespace TurnBasedGame.IdentityService.Application.Commands.BanPlayer;

public sealed class BanPlayerCommandHandler(IPlayerProfileRepository repository)
    : IRequestHandler<BanPlayerCommand, Result>
{
    public async Task<Result> Handle(BanPlayerCommand cmd, CancellationToken ct)
    {
        var profile = await repository.GetByIdAsync(cmd.PlayerId, ct).ConfigureAwait(false);
        if (profile is null)
            return DomainErrors.PlayerProfile.NotFound(cmd.PlayerId);

        return profile.Ban(cmd.BannedByAdminId, cmd.Reason);
    }
}
