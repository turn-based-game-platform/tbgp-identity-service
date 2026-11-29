using MediatR;
using Platform.Shared.Kernel.Paging;
using TurnBasedGame.IdentityService.Application.Dto;
using TurnBasedGame.IdentityService.Domain.Repositories;

namespace TurnBasedGame.IdentityService.Application.Queries.GetAdminPlayers;

public sealed class GetAdminPlayersQueryHandler(IPlayerProfileRepository repository)
    : IRequestHandler<GetAdminPlayersQuery, OffsetPage<AdminAccountDto>>
{
    public async Task<OffsetPage<AdminAccountDto>> Handle(GetAdminPlayersQuery query, CancellationToken ct)
    {
        var page = await repository.GetAccountRegistryAsync(query.Page, query.Q, query.Status, ct);
        return page.Map(AdminAccountDto.FromEntry);
    }
}
