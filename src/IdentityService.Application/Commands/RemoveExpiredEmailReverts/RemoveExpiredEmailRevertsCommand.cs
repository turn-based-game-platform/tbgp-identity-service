using MediatR;
using Platform.Shared.Kernel.Abstractions;
using Platform.Shared.Kernel.Primitives;

namespace TurnBasedGame.IdentityService.Application.Commands.RemoveExpiredEmailReverts;

/// <summary>
/// Removes the ways back of the e-mail changes whose <c>Auth:EmailRevertLifetime</c> has passed, used or not — a record
/// holds a previous address, kept no longer than its link may work. The scheduler's job sends it; the result is how many.
/// </summary>
public sealed record RemoveExpiredEmailRevertsCommand : IRequest<Result<int>>, ICommand<Result<int>>;
