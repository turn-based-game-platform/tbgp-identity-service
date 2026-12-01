using MediatR;
using Platform.Shared.Kernel.Abstractions;
using Platform.Shared.Kernel.Primitives;

namespace TurnBasedGame.IdentityService.Application.Commands.AddPasskey;

/// <summary>
/// The key the browser made (<c>CredentialJson</c>) added to the account under <c>Name</c>, by the token of the emailed
/// link that asked for it. <c>SignedInWithAPasskey</c> — whether the person adding it signed in here with one of the
/// account's keys.
/// </summary>
public sealed record AddPasskeyCommand(Guid AccountId, string Token, string? Name, string CredentialJson, bool SignedInWithAPasskey)
    : IRequest<Result>, ICommand<Result>;
