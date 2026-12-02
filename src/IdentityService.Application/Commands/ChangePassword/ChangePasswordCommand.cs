using MediatR;
using Platform.Shared.Kernel.Abstractions;
using Platform.Shared.Kernel.Primitives;

namespace TurnBasedGame.IdentityService.Application.Commands.ChangePassword;

/// <summary>
/// The account's own password changed, its current one given from the request's <c>ClientNetwork</c> — which a wrong
/// current password counts for.
/// </summary>
public sealed record ChangePasswordCommand(Guid AccountId, string CurrentPassword, string NewPassword, string ClientNetwork)
    : IRequest<Result>, ICommand<Result>;
