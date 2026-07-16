using FluentValidation;
using TurnBasedGame.IdentityService.Application.Commands.UpdateDisplayName;

namespace TurnBasedGame.IdentityService.Application.Validation;

public sealed class UpdateDisplayNameCommandValidator : AbstractValidator<UpdateDisplayNameCommand>
{
    public UpdateDisplayNameCommandValidator()
    {
        RuleFor(x => x.DisplayName)
            .NotEmpty().WithMessage("Display name is required.")
            .MaximumLength(50).WithMessage("Display name must not exceed 50 characters.");
    }
}
