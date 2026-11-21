using MediatR;
using Platform.Shared.Kernel.Paging;
using TurnBasedGame.IdentityService.Application.Dto;
using TurnBasedGame.IdentityService.Domain.Repositories;

namespace TurnBasedGame.IdentityService.Application.Queries.GetPlayers;

public sealed class GetPlayersQueryHandler(IPlayerProfileRepository repository)
    : IRequestHandler<GetPlayersQuery, CursorPage<PlayerProfileDto>>
{
    public async Task<CursorPage<PlayerProfileDto>> Handle(GetPlayersQuery query, CancellationToken ct)
    {
        var page = await repository.GetPickerAsync(query.Page, query.Q, ct);
        return page.Map(PlayerProfileDto.FromEntity);
    }
}
