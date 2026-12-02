using FluentValidation;
using TurnBasedGame.IdentityService.Application.Commands.RecoverAccount;
using TurnBasedGame.IdentityService.Domain.Entities;

namespace TurnBasedGame.IdentityService.Application.Validation;

public sealed class RecoverAccountCommandValidator : AbstractValidator<RecoverAccountCommand>
{
    public RecoverAccountCommandValidator()
    {
        // The registration's rule of an address.
        RuleFor(x => x.NewEmail).NotEmpty().EmailAddress().MaximumLength(EmailAddresses.MaxLength);
    }
}
