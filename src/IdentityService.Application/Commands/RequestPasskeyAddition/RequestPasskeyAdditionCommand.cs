using MediatR;
using Platform.Shared.Kernel.Abstractions;
using Platform.Shared.Kernel.Primitives;

namespace TurnBasedGame.IdentityService.Application.Commands.RequestPasskeyAddition;

/// <summary>The account asks to add a passkey: a link to its address makes the key.</summary>
public sealed record RequestPasskeyAdditionCommand(Guid AccountId) : IRequest<Result>, ICommand<Result>;
