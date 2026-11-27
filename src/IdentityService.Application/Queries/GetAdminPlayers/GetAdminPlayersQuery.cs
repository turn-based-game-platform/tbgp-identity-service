using MediatR;
using Platform.Shared.Kernel.Paging;
using TurnBasedGame.IdentityService.Application.Dto;
using TurnBasedGame.IdentityService.Domain.Entities;

namespace TurnBasedGame.IdentityService.Application.Queries.GetAdminPlayers;

/// <summary>
/// A page of the accounts' registry: accounts whose nickname, display name or e-mail contains <see cref="Q"/>, in
/// <see cref="Status"/>.
/// </summary>
public sealed record GetAdminPlayersQuery(OffsetPageRequest Page, string? Q = null, PlayerStatus? Status = null)
    : IRequest<OffsetPage<AdminAccountDto>>;
