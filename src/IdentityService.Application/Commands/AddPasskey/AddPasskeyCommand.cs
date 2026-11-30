using MediatR;
using Platform.Shared.Kernel.Abstractions;
using Platform.Shared.Kernel.Primitives;

namespace TurnBasedGame.IdentityService.Application.Commands.AddPasskey;

/// <summary>
/// The key the browser made (<c>CredentialJson</c>) added to the account under <c>Name</c>, by the token of the emailed
/// link that asked for it.
/// </summary>
public sealed record AddPasskeyCommand(Guid AccountId, string Token, string? Name, string CredentialJson) : IRequest<Result>, ICommand<Result>;
