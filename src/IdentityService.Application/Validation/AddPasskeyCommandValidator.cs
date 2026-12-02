using FluentValidation;
using TurnBasedGame.IdentityService.Application.Commands.AddPasskey;
using TurnBasedGame.IdentityService.Domain.Entities;

namespace TurnBasedGame.IdentityService.Application.Validation;

public sealed class AddPasskeyCommandValidator : AbstractValidator<AddPasskeyCommand>
{
    public AddPasskeyCommandValidator()
    {
        RuleFor(x => x.Token).NotEmpty();
        RuleFor(x => x.Name).MaximumLength(Passkeys.MaxNameLength);
        RuleFor(x => x.CredentialJson).NotEmpty();
    }
}
