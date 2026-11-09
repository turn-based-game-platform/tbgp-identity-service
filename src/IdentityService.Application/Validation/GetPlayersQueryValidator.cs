using FluentValidation;
using Platform.Shared.Validation;
using TurnBasedGame.IdentityService.Application.Queries.GetPlayers;
using TurnBasedGame.IdentityService.Domain.Repositories;

namespace TurnBasedGame.IdentityService.Application.Validation;

public sealed class GetPlayersQueryValidator : AbstractValidator<GetPlayersQuery>
{
    public GetPlayersQueryValidator()
    {
        Include(new CursorPageRules<GetPlayersQuery>(x => x.Page, PlayerLists.PickerSorts));
        RuleFor(x => x.Q).ValidSearch();
    }
}
