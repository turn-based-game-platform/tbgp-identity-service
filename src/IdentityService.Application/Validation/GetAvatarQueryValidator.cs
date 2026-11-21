using FluentValidation;
using TurnBasedGame.IdentityService.Application.Avatars;
using TurnBasedGame.IdentityService.Application.Queries.GetAvatar;

namespace TurnBasedGame.IdentityService.Application.Validation;

public sealed class GetAvatarQueryValidator : AbstractValidator<GetAvatarQuery>
{
    public GetAvatarQueryValidator()
    {
        RuleFor(x => x.Size)
            .Must(size => AvatarSizes.All.Contains(size))
            .WithMessage($"Size must be one of {string.Join(", ", AvatarSizes.All)}.")
            .OverridePropertyName("size");
    }
}
