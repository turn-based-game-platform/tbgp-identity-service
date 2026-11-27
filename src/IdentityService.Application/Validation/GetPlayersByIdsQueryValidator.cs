using FluentValidation;
using TurnBasedGame.IdentityService.Application.Queries.GetPlayersByIds;

namespace TurnBasedGame.IdentityService.Application.Validation;

public sealed class GetPlayersByIdsQueryValidator : AbstractValidator<GetPlayersByIdsQuery>
{
    public GetPlayersByIdsQueryValidator()
    {
        RuleFor(x => x.Ids.Count)
            .LessThanOrEqualTo(GetPlayersByIdsQuery.MaxIds)
            .OverridePropertyName(nameof(GetPlayersByIdsQuery.Ids))
            .WithMessage($"At most {GetPlayersByIdsQuery.MaxIds} ids at a time.");
    }
}
