using MediatR;
using Platform.Shared.Kernel.Abstractions;
using Platform.Shared.Kernel.Primitives;

namespace TurnBasedGame.IdentityService.Application.Commands.RequestPasskeyAddition;

/// <summary>
/// The account asks to add a passkey: a link to its address makes the key. <c>SignedInWithAPasskey</c> — whether the
/// person asking signed in here with one of its keys.
/// </summary>
public sealed record RequestPasskeyAdditionCommand(Guid AccountId, bool SignedInWithAPasskey) : IRequest<Result>, ICommand<Result>;
