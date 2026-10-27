using MediatR;
using TurnBasedGame.IdentityService.Application.Dto;

namespace TurnBasedGame.IdentityService.Application.Queries.GetPlayersByIds;

/// <summary>
/// Resolves player profiles for a set of user ids. Used by the User BFF to turn the
/// online-player ids (from its presence set) into displayable profiles.
/// </summary>
public sealed record GetPlayersByIdsQuery(IReadOnlyCollection<Guid> UserIds) : IRequest<List<PlayerProfileDto>>;
