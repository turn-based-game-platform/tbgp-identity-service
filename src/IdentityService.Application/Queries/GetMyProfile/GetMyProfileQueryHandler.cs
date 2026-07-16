using MediatR;
using TurnBasedGame.IdentityService.Application.Dto;
using TurnBasedGame.IdentityService.Domain.Repositories;

namespace TurnBasedGame.IdentityService.Application.Queries.GetMyProfile;

public sealed class GetMyProfileQueryHandler(IPlayerProfileRepository repository)
    : IRequestHandler<GetMyProfileQuery, PlayerProfileDto?>
{
    public async Task<PlayerProfileDto?> Handle(GetMyProfileQuery query, CancellationToken ct)
    {
        var profile = await repository.GetByUserIdAsync(query.UserId, ct).ConfigureAwait(false);
        return profile is null ? null : PlayerProfileDto.FromEntity(profile);
    }
}
