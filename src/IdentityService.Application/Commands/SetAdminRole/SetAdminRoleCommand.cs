using MediatR;
using Platform.Shared.Kernel.Abstractions;
using Platform.Shared.Kernel.Primitives;

namespace TurnBasedGame.IdentityService.Application.Commands.SetAdminRole;

/// <summary>The owner gives a player the admin role (<paramref name="IsAdmin"/>) or takes it away.</summary>
public sealed record SetAdminRoleCommand(Guid PlayerId, bool IsAdmin) : IRequest<Result>, ICommand<Result>;
