using FluentValidation;
using TurnBasedGame.IdentityService.Application.Commands.RequestEmailChange;
using TurnBasedGame.IdentityService.Domain.Entities;

namespace TurnBasedGame.IdentityService.Application.Validation;

public sealed class RequestEmailChangeCommandValidator : AbstractValidator<RequestEmailChangeCommand>
{
    public RequestEmailChangeCommandValidator()
    {
        // The registration's rule of an address.
        RuleFor(x => x.NewEmail).NotEmpty().EmailAddress().MaximumLength(EmailAddresses.MaxLength);
        RuleFor(x => x.CurrentPassword).NotEmpty().MaximumLength(Passwords.MaxLength);
    }
}
