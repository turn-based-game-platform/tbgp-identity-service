using MediatR;
using Platform.Shared.Kernel.Abstractions;
using Platform.Shared.Kernel.Primitives;

namespace TurnBasedGame.IdentityService.Application.Commands.ConfirmEmail;

/// <summary>
/// Confirms a user's email address using the token issued at registration.
/// </summary>
public sealed record ConfirmEmailCommand(Guid UserId, string Token)
    : IRequest<Result>, ICommand<Result>;
