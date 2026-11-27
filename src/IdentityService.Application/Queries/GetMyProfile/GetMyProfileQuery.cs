using MediatR;
using Platform.Shared.Kernel.Primitives;
using TurnBasedGame.IdentityService.Application.Dto;

namespace TurnBasedGame.IdentityService.Application.Queries.GetMyProfile;

public sealed record GetMyProfileQuery(Guid UserId) : IRequest<Result<PlayerProfileDto>>;
