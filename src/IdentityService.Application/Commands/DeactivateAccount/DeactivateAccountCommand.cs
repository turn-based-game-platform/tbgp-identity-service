using MediatR;
using Platform.Shared.Kernel.Abstractions;
using Platform.Shared.Kernel.Primitives;

namespace TurnBasedGame.IdentityService.Application.Commands.DeactivateAccount;

public sealed record DeactivateAccountCommand(Guid UserId) : IRequest<Result>, ICommand<Result>;
