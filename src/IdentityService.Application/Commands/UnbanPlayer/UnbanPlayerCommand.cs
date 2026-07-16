using MediatR;
using Platform.Shared.Kernel.Primitives;

namespace TurnBasedGame.IdentityService.Application.Commands.UnbanPlayer;

public sealed record UnbanPlayerCommand(Guid PlayerId) : IRequest<Result>;
