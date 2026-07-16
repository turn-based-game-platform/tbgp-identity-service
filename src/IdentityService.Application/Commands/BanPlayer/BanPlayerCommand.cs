using MediatR;
using Platform.Shared.Kernel.Primitives;

namespace TurnBasedGame.IdentityService.Application.Commands.BanPlayer;

public sealed record BanPlayerCommand(Guid PlayerId, Guid BannedByAdminId, string Reason) : IRequest<Result>;
