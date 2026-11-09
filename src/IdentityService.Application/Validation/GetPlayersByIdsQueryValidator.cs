using FluentValidation;
using TurnBasedGame.IdentityService.Application.Queries.GetPlayersByIds;

namespace TurnBasedGame.IdentityService.Application.Validation;

public sealed class GetPlayersByIdsQueryValidator : AbstractValidator<GetPlayersByIdsQuery>
{
    public GetPlayersByIdsQueryValidator()
    {
        RuleFor(x => x.UserIds.Count)
            .LessThanOrEqualTo(GetPlayersByIdsQuery.MaxUserIds)
            .OverridePropertyName(nameof(GetPlayersByIdsQuery.UserIds))
            .WithMessage($"At most {GetPlayersByIdsQuery.MaxUserIds} user ids at a time.");
    }
}
