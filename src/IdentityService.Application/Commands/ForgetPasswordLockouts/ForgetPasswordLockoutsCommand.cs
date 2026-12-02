using MediatR;
using Platform.Shared.Kernel.Abstractions;
using Platform.Shared.Kernel.Primitives;

namespace TurnBasedGame.IdentityService.Application.Commands.ForgetPasswordLockouts;

/// <summary>
/// Forgets the pairs of an account and a client network whose last wrong password is <c>Auth:Lockout:ForgetAfter</c> old,
/// their locks with them — a pair keeps a client's network, kept no longer than it guards anything. The scheduler's job
/// sends it; the result is how many.
/// </summary>
public sealed record ForgetPasswordLockoutsCommand : IRequest<Result<int>>, ICommand<Result<int>>;
