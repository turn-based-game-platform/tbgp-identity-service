using MediatR;
using Platform.Shared.Kernel.Abstractions;
using Platform.Shared.Kernel.Primitives;

namespace TurnBasedGame.IdentityService.Application.Commands.RemoveUnconfirmedAccounts;

/// <summary>
/// Removes the accounts whose address was never confirmed within <c>Auth:UnconfirmedAccountLifetime</c> of their
/// registration, with their players: their addresses and nicknames are free again. Answers how many went.
/// </summary>
public sealed record RemoveUnconfirmedAccountsCommand : IRequest<Result<int>>, ICommand<Result<int>>;
