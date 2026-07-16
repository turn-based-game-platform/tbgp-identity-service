using MediatR;
using Platform.Shared.Kernel.Primitives;
using TurnBasedGame.IdentityService.Domain.Errors;
using TurnBasedGame.IdentityService.Domain.Repositories;

namespace TurnBasedGame.IdentityService.Application.Commands.UpdateDisplayName;

public sealed class UpdateDisplayNameCommandHandler(IPlayerProfileRepository repository)
    : IRequestHandler<UpdateDisplayNameCommand, Result>
{
    public async Task<Result> Handle(UpdateDisplayNameCommand cmd, CancellationToken ct)
    {
        var profile = await repository.GetByUserIdAsync(cmd.PlayerId, ct).ConfigureAwait(false);
        if (profile is null)
            return DomainErrors.PlayerProfile.NotFoundByUserId(cmd.PlayerId);

        return profile.SetDisplayName(cmd.DisplayName);
    }
}
