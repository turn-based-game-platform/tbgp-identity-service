using MediatR;
using Platform.Shared.Kernel.Paging;
using TurnBasedGame.IdentityService.Application.Dto;

namespace TurnBasedGame.IdentityService.Application.Queries.GetPlayers;

/// <summary>A page of the player picker: players whose name contains <see cref="Q"/>, by name, banned and deactivated excluded.</summary>
public sealed record GetPlayersQuery(CursorPageRequest Page, string? Q = null)
    : IRequest<CursorPage<PlayerProfileDto>>;
