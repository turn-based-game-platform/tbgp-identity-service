using MediatR;
using Platform.Shared.Kernel.Abstractions;
using Platform.Shared.Kernel.Primitives;

namespace TurnBasedGame.IdentityService.Application.Commands.Register;

/// <summary>
/// Registers a new player: creates the account and its player under the account's id, and queues the confirmation
/// email. <see cref="ReturnUrl"/> (a local path, already checked) is where confirming leads back to. An address another
/// account holds succeeds alike — nothing is made, and the holder is told someone tried — so the answer says nothing of
/// which addresses are taken.
/// </summary>
public sealed record RegisterCommand(string Email, string Password, string Nickname, string? ReturnUrl)
    : IRequest<Result>, ICommand<Result>;
