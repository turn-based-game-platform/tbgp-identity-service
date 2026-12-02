using MediatR;
using Platform.Shared.Kernel.Abstractions;
using Platform.Shared.Kernel.Primitives;

namespace TurnBasedGame.IdentityService.Application.Commands.RecoverAccount;

/// <summary>
/// Gives the account back to a person who lost both its mailbox and its password, by the operator's command on the server:
/// the address <see cref="NewEmail"/> becomes the account's, confirmed, whatever the account was signed in with ends, its
/// keys go, and a link setting a new password goes to the new address. Never a route: the operator's access to the server
/// is the barrier.
/// </summary>
public sealed record RecoverAccountCommand(Guid AccountId, string NewEmail) : IRequest<Result>, ICommand<Result>;
