using MediatR;
using Platform.Shared.Kernel.Primitives;
using TurnBasedGame.IdentityService.Application.Dto;

namespace TurnBasedGame.IdentityService.Application.Queries.GetPlayerById;

public sealed record GetPlayerByIdQuery(Guid PlayerId) : IRequest<Result<PlayerProfileDto>>;
