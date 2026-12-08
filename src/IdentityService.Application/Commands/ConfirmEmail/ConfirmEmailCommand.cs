using MediatR;
using Platform.Shared.Kernel.Abstractions;
using Platform.Shared.Kernel.Primitives;

namespace TurnBasedGame.IdentityService.Application.Commands.ConfirmEmail;

/// <summary>
/// Confirms the account's e-mail address by the token of its emailed link (the registration's or a resend's).
/// </summary>
public sealed record ConfirmEmailCommand(Guid UserId, string Token)
    : IRequest<Result>, ICommand<Result>;
