using MediatR;
using Platform.Shared.Kernel.Abstractions;
using Platform.Shared.Kernel.Primitives;

namespace TurnBasedGame.IdentityService.Application.Commands.Register;

/// <summary>
/// Registers a new player: creates the Identity account and the product PlayerProfile.
/// Returns the new user ID.
/// </summary>
public sealed record RegisterCommand(string Email, string Password, string DisplayName)
    : IRequest<Result<Guid>>, ICommand<Result<Guid>>;
