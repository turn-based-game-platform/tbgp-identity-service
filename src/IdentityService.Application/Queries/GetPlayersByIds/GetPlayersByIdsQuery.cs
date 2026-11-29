using MediatR;
using Platform.Shared.Kernel.Paging;
using TurnBasedGame.IdentityService.Application.Dto;

namespace TurnBasedGame.IdentityService.Application.Queries.GetPlayersByIds;

/// <summary>
/// Resolves the public profiles of a set of player ids — the authors in a chat, the players of a game — at most
/// <see cref="MaxIds"/> at a time (a list bounded without paging).
/// </summary>
public sealed record GetPlayersByIdsQuery(IReadOnlyCollection<Guid> Ids) : IRequest<List<PlayerProfileDto>>
{
    /// <summary>The most ids one request may resolve — the size of a list page.</summary>
    public const int MaxIds = ListLimits.MaxLimit;
}
