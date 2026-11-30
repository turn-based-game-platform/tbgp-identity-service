using MediatR;
using Platform.Shared.Kernel.Abstractions;
using Platform.Shared.Kernel.Primitives;

namespace TurnBasedGame.IdentityService.Application.Commands.RemovePasskey;

/// <summary>The account's key <c>PasskeyId</c> removed by the token of the emailed link that asked for it.</summary>
public sealed record RemovePasskeyCommand(Guid AccountId, string PasskeyId, string Token) : IRequest<Result>, ICommand<Result>;
