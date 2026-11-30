using MediatR;
using Platform.Shared.Kernel.Abstractions;
using Platform.Shared.Kernel.Primitives;

namespace TurnBasedGame.IdentityService.Application.Commands.ResetPassword;

/// <summary>A forgotten password set anew by the token of an emailed link.</summary>
public sealed record ResetPasswordCommand(Guid AccountId, string Token, string NewPassword) : IRequest<Result>, ICommand<Result>;
