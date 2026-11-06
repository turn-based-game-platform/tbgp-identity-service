using FluentValidation;
using TurnBasedGame.IdentityService.Application.Commands.UpdateDisplayName;

namespace TurnBasedGame.IdentityService.Application.Validation;

public sealed class UpdateDisplayNameCommandValidator : AbstractValidator<UpdateDisplayNameCommand>
{
    public UpdateDisplayNameCommandValidator()
    {
        RuleFor(x => x.DisplayName).ValidDisplayName();
    }
}
