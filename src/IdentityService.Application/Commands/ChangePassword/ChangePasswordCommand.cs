using MediatR;
using Platform.Shared.Kernel.Abstractions;
using Platform.Shared.Kernel.Primitives;

namespace TurnBasedGame.IdentityService.Application.Commands.ChangePassword;

/// <summary>The account's own password changed, its current one given.</summary>
public sealed record ChangePasswordCommand(Guid AccountId, string CurrentPassword, string NewPassword) : IRequest<Result>, ICommand<Result>;
