using MediatR;
using TurnBasedGame.IdentityService.Application.Dto;
using TurnBasedGame.IdentityService.Domain.Repositories;

namespace TurnBasedGame.IdentityService.Application.Queries.GetPlayerById;

public sealed class GetPlayerByIdQueryHandler(IPlayerProfileRepository repository)
    : IRequestHandler<GetPlayerByIdQuery, PlayerProfileDto?>
{
    public async Task<PlayerProfileDto?> Handle(GetPlayerByIdQuery query, CancellationToken ct)
    {
        var profile = await repository.GetByIdAsync(query.PlayerId, ct).ConfigureAwait(false);
        return profile is null ? null : PlayerProfileDto.FromEntity(profile);
    }
}
