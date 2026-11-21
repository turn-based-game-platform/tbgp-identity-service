using MediatR;
using Platform.Shared.Kernel.Abstractions;
using Platform.Shared.Kernel.Primitives;

namespace TurnBasedGame.IdentityService.Application.Commands.ReactivatePlayer;

public sealed record ReactivatePlayerCommand(Guid PlayerId) : IRequest<Result>, ICommand<Result>;
