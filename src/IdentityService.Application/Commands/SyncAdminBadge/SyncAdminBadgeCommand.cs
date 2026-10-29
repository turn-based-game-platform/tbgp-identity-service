using MediatR;
using Platform.Shared.Kernel.Abstractions;
using Platform.Shared.Kernel.Primitives;

namespace TurnBasedGame.IdentityService.Application.Commands.SyncAdminBadge;

/// <summary>
/// Brings a player's admin badge in line with the account's role. Sent by the sign-in flow, which reads the
/// roles anyway to decide the granted scopes.
/// </summary>
public sealed record SyncAdminBadgeCommand(Guid UserId, bool IsAdmin) : IRequest<Result>, ICommand<Result>;
