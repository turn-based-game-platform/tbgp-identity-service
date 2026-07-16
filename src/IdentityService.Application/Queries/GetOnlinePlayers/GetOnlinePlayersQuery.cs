using MediatR;
using TurnBasedGame.IdentityService.Application.Dto;

namespace TurnBasedGame.IdentityService.Application.Queries.GetOnlinePlayers;

public sealed record GetOnlinePlayersQuery : IRequest<List<PlayerProfileDto>>;
