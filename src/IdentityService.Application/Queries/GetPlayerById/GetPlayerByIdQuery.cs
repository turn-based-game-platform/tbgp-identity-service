using MediatR;
using TurnBasedGame.IdentityService.Application.Dto;

namespace TurnBasedGame.IdentityService.Application.Queries.GetPlayerById;

public sealed record GetPlayerByIdQuery(Guid PlayerId) : IRequest<PlayerProfileDto?>;
