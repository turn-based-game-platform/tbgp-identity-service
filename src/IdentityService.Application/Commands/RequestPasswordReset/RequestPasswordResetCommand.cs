using MediatR;
using Platform.Shared.Kernel.Abstractions;
using Platform.Shared.Kernel.Primitives;

namespace TurnBasedGame.IdentityService.Application.Commands.RequestPasswordReset;

/// <summary>
/// "Forgot your password": a reset link for the account behind <paramref name="Email"/>, if it may have one. It succeeds
/// whatever the address, so the answer says nothing of the accounts. <paramref name="ReturnUrl"/> — a local path already
/// checked — is where the reset leads on to.
/// </summary>
public sealed record RequestPasswordResetCommand(string? Email, string? ReturnUrl) : IRequest<Result>, ICommand<Result>;
