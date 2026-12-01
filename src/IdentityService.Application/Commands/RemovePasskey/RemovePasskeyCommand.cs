using MediatR;
using Platform.Shared.Kernel.Abstractions;
using Platform.Shared.Kernel.Primitives;

namespace TurnBasedGame.IdentityService.Application.Commands.RemovePasskey;

/// <summary>
/// The account's key <c>PasskeyId</c> removed by the token of the emailed link that asked for it.
/// <c>SignedInWithAPasskey</c> — whether the person removing it signed in here with one of the account's keys.
/// </summary>
public sealed record RemovePasskeyCommand(Guid AccountId, string PasskeyId, string Token, bool SignedInWithAPasskey)
    : IRequest<Result>, ICommand<Result>;
