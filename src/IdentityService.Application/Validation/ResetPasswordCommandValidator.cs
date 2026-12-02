using FluentValidation;
using TurnBasedGame.IdentityService.Application.Commands.ResetPassword;

namespace TurnBasedGame.IdentityService.Application.Validation;

public sealed class ResetPasswordCommandValidator : AbstractValidator<ResetPasswordCommand>
{
    public ResetPasswordCommandValidator()
    {
        RuleFor(x => x.AccountId).NotEmpty();
        RuleFor(x => x.Token).NotEmpty();

        // The account's names are its own, not the request's, and the current password is not given: the handler checks
        // both, once the link holds.
        RuleFor(x => x.NewPassword).ValidPassword();
    }
}
