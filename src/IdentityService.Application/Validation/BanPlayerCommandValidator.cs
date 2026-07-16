using FluentValidation;
using TurnBasedGame.IdentityService.Application.Commands.BanPlayer;

namespace TurnBasedGame.IdentityService.Application.Validation;

public sealed class BanPlayerCommandValidator : AbstractValidator<BanPlayerCommand>
{
    public BanPlayerCommandValidator()
    {
        RuleFor(x => x.Reason)
            .NotEmpty().WithMessage("Ban reason is required.")
            .MaximumLength(500).WithMessage("Ban reason must not exceed 500 characters.");
    }
}
