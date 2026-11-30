using FluentValidation;
using TurnBasedGame.IdentityService.Application.Commands.Register;
using TurnBasedGame.IdentityService.Domain.Entities;

namespace TurnBasedGame.IdentityService.Application.Validation;

public sealed class RegisterCommandValidator : AbstractValidator<RegisterCommand>
{
    public RegisterCommandValidator()
    {
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(EmailAddresses.MaxLength);
        RuleFor(x => x.Password).ValidPassword(x => x.Email, x => x.Nickname);
        RuleFor(x => x.Nickname).ValidNickname();
    }
}
