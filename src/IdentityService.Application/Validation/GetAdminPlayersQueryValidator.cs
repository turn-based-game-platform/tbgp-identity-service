using FluentValidation;
using Platform.Shared.Validation;
using TurnBasedGame.IdentityService.Application.Queries.GetAdminPlayers;
using TurnBasedGame.IdentityService.Domain.Repositories;

namespace TurnBasedGame.IdentityService.Application.Validation;

public sealed class GetAdminPlayersQueryValidator : AbstractValidator<GetAdminPlayersQuery>
{
    public GetAdminPlayersQueryValidator()
    {
        Include(new OffsetPageRules<GetAdminPlayersQuery>(x => x.Page, PlayerLists.AdminSorts));
        RuleFor(x => x.Q).ValidSearch();
    }
}
