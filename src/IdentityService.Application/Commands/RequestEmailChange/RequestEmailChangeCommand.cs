using MediatR;
using Platform.Shared.Kernel.Abstractions;
using Platform.Shared.Kernel.Primitives;

namespace TurnBasedGame.IdentityService.Application.Commands.RequestEmailChange;

/// <summary>
/// The account's own e-mail address to change to <c>NewEmail</c>, its current password given from the request's
/// <c>ClientNetwork</c> — which a wrong current password counts for.
/// </summary>
public sealed record RequestEmailChangeCommand(Guid AccountId, string NewEmail, string CurrentPassword, string ClientNetwork)
    : IRequest<Result>, ICommand<Result>;
