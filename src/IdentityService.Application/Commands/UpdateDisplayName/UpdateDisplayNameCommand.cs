using MediatR;
using Platform.Shared.Kernel.Abstractions;
using Platform.Shared.Kernel.Primitives;

namespace TurnBasedGame.IdentityService.Application.Commands.UpdateDisplayName;

public sealed record UpdateDisplayNameCommand(Guid PlayerId, string DisplayName)
    : IRequest<Result>, ICommand<Result>;
