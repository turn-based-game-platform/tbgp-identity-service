using MediatR;
using Platform.Shared.Kernel.Abstractions;
using Platform.Shared.Kernel.Primitives;

namespace TurnBasedGame.IdentityService.Application.Commands.ConfirmEmailChange;

/// <summary>The account's e-mail address changed to <c>NewEmail</c> by the token its emailed link carries.</summary>
public sealed record ConfirmEmailChangeCommand(Guid AccountId, string NewEmail, string Token) : IRequest<Result>, ICommand<Result>;
