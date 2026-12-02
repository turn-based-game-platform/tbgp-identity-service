using MediatR;
using Platform.Shared.Kernel.Abstractions;
using Platform.Shared.Kernel.Primitives;

namespace TurnBasedGame.IdentityService.Application.Commands.RequestPasskeyRemoval;

/// <summary>
/// The account asks to remove its passkey <c>PasskeyId</c> (base64url): a link to its address removes it.
/// <c>SignedInWithAPasskey</c> — whether the person asking signed in here with one of its keys.
/// </summary>
public sealed record RequestPasskeyRemovalCommand(Guid AccountId, string PasskeyId, bool SignedInWithAPasskey) : IRequest<Result>, ICommand<Result>;
