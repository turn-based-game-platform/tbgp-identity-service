using FluentValidation;
using TurnBasedGame.IdentityService.Application.Commands.Register;

namespace TurnBasedGame.IdentityService.Application.Validation;

public sealed class RegisterCommandValidator : AbstractValidator<RegisterCommand>
{
    public RegisterCommandValidator()
    {
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(256);
        RuleFor(x => x.Password).ValidPassword(x => x.Email, x => x.Nickname);
        RuleFor(x => x.Nickname).ValidNickname();
    }
}
