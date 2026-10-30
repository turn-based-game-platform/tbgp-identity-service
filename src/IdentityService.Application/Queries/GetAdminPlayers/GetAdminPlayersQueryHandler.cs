using MediatR;
using Platform.Shared.Kernel.Paging;
using TurnBasedGame.IdentityService.Application.Dto;
using TurnBasedGame.IdentityService.Domain.Repositories;

namespace TurnBasedGame.IdentityService.Application.Queries.GetAdminPlayers;

public sealed class GetAdminPlayersQueryHandler(IPlayerProfileRepository repository)
    : IRequestHandler<GetAdminPlayersQuery, OffsetPage<AdminPlayerDto>>
{
    public async Task<OffsetPage<AdminPlayerDto>> Handle(GetAdminPlayersQuery query, CancellationToken ct)
    {
        var page = await repository.GetAdminRegistryAsync(query.Page, query.Q, query.Status, ct);
        return page.Map(AdminPlayerDto.FromEntry);
    }
}
