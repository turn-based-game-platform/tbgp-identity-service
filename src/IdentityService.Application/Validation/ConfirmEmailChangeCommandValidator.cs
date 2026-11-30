using FluentValidation;
using TurnBasedGame.IdentityService.Application.Commands.ConfirmEmailChange;

namespace TurnBasedGame.IdentityService.Application.Validation;

public sealed class ConfirmEmailChangeCommandValidator : AbstractValidator<ConfirmEmailChangeCommand>
{
    public ConfirmEmailChangeCommandValidator()
    {
        RuleFor(x => x.AccountId).NotEmpty();
        RuleFor(x => x.NewEmail).NotEmpty();
        RuleFor(x => x.Token).NotEmpty();
    }
}
