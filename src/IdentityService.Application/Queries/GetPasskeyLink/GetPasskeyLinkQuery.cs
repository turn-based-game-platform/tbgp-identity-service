using MediatR;
using Platform.Shared.Kernel.Primitives;
using TurnBasedGame.IdentityService.Application.Abstractions;

namespace TurnBasedGame.IdentityService.Application.Queries.GetPasskeyLink;

/// <summary>
/// Whether an emailed link changing the account's passkeys still carries out its change: an addition (no
/// <c>PasskeyId</c>), or the removal of the key <c>PasskeyId</c> — which it returns, for its page to name.
/// </summary>
public sealed record GetPasskeyLinkQuery(Guid AccountId, string Token, string? PasskeyId) : IRequest<Result<AccountPasskey?>>;
