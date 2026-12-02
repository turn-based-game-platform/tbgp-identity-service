using FluentValidation;
using TurnBasedGame.IdentityService.Application.Commands.RemovePasskey;
using TurnBasedGame.IdentityService.Domain.Entities;

namespace TurnBasedGame.IdentityService.Application.Validation;

public sealed class RemovePasskeyCommandValidator : AbstractValidator<RemovePasskeyCommand>
{
    public RemovePasskeyCommandValidator()
    {
        RuleFor(x => x.PasskeyId).NotEmpty().MaximumLength(Passkeys.MaxIdLength);
        RuleFor(x => x.Token).NotEmpty();
    }
}
