using MediatR;
using Platform.Shared.Kernel.Abstractions;
using Platform.Shared.Kernel.Primitives;

namespace TurnBasedGame.IdentityService.Application.Commands.RevertEmailChange;

/// <summary>
/// Gives an account's previous address back by the link of the change's notice, with <see cref="NewPassword"/>: no sign-in
/// asked — whoever changed the address may have changed the password too.
/// </summary>
public sealed record RevertEmailChangeCommand(Guid RevertId, string Token, string NewPassword) : IRequest<Result>, ICommand<Result>;
