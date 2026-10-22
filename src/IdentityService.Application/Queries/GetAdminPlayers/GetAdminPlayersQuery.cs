using MediatR;
using TurnBasedGame.IdentityService.Application.Dto;

namespace TurnBasedGame.IdentityService.Application.Queries.GetAdminPlayers;

public sealed record GetAdminPlayersQuery(int Page, int PageSize) : IRequest<(List<PlayerProfileDto> Items, int TotalCount)>;
