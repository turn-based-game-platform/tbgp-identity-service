using MediatR;
using Platform.Shared.Kernel.Abstractions;
using Platform.Shared.Kernel.Primitives;

namespace TurnBasedGame.IdentityService.Application.Commands.DeactivatePlayer;

/// <summary>Admin-initiated deactivation of a player by profile id (mirrors ban).</summary>
public sealed record DeactivatePlayerCommand(Guid PlayerId) : IRequest<Result>, ICommand<Result>;
