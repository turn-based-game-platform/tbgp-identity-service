using FluentValidation;
using TurnBasedGame.IdentityService.Application.Commands.ConfirmEmail;

namespace TurnBasedGame.IdentityService.Application.Validation;

public sealed class ConfirmEmailCommandValidator : AbstractValidator<ConfirmEmailCommand>
{
    public ConfirmEmailCommandValidator()
    {
        RuleFor(x => x.UserId).NotEmpty();
        RuleFor(x => x.Token).NotEmpty();
    }
}
