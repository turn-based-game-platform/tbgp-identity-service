using MediatR;
using Platform.Shared.Kernel.Abstractions;
using Platform.Shared.Kernel.Primitives;

namespace TurnBasedGame.IdentityService.Application.Commands.UpdateDisplayName;

/// <summary>Sets the caller's own display name; none, or a blank one, clears it.</summary>
public sealed record UpdateDisplayNameCommand(Guid PlayerId, string? DisplayName)
    : IRequest<Result>, ICommand<Result>;
