using MediatR;
using Platform.Shared.Kernel.Abstractions;
using Platform.Shared.Kernel.Primitives;

namespace TurnBasedGame.IdentityService.Application.Commands.DeactivatePlayer;

/// <summary>An admin closes a player's account; an admin's or the owner's is refused.</summary>
public sealed record DeactivatePlayerCommand(Guid PlayerId) : IRequest<Result>, ICommand<Result>;
