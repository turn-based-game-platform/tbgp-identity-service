using FluentValidation;
using TurnBasedGame.IdentityService.Application.Commands.RevertEmailChange;

namespace TurnBasedGame.IdentityService.Application.Validation;

public sealed class RevertEmailChangeCommandValidator : AbstractValidator<RevertEmailChangeCommand>
{
    public RevertEmailChangeCommandValidator()
    {
        // The password's rule; its names are the handler's, which reads them from the account.
        RuleFor(x => x.NewPassword).ValidPassword();
    }
}
