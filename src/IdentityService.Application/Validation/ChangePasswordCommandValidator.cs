using FluentValidation;
using TurnBasedGame.IdentityService.Application.Commands.ChangePassword;
using TurnBasedGame.IdentityService.Domain.Entities;
using TurnBasedGame.IdentityService.Domain.Errors;

namespace TurnBasedGame.IdentityService.Application.Validation;

public sealed class ChangePasswordCommandValidator : AbstractValidator<ChangePasswordCommand>
{
    public ChangePasswordCommandValidator()
    {
        RuleFor(x => x.CurrentPassword).NotEmpty().MaximumLength(Passwords.MaxLength);

        // The account's names are its own, not the request's: the handler checks them. Once the current password is
        // checked, the same text is the same password.
        RuleFor(x => x.NewPassword).ValidPassword()
            .NotEqual(x => x.CurrentPassword, StringComparer.Ordinal)
            .WithErrorCode(DomainErrors.Account.PasswordUnchangedCode)
            .WithMessage(DomainErrors.Account.PasswordUnchangedMessage);
    }
}
