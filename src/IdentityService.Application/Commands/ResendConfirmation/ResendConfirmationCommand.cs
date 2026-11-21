using MediatR;
using Platform.Shared.Kernel.Abstractions;
using Platform.Shared.Kernel.Primitives;

namespace TurnBasedGame.IdentityService.Application.Commands.ResendConfirmation;

/// <summary>
/// Sends a fresh confirmation email to an account still waiting for confirmation; the links sent before stop
/// working. Succeeds whatever the address — unknown, already confirmed, banned, deactivated or within the
/// cooldown, nothing is sent — so the caller can answer the same every time and reveal nothing about accounts.
/// <see cref="ReturnUrl"/> (a local path, already checked) is where confirming leads back to.
/// </summary>
public sealed record ResendConfirmationCommand(string? Email, string? ReturnUrl)
    : IRequest<Result>, ICommand<Result>;
