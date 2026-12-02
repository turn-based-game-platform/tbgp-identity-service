using FluentValidation;
using TurnBasedGame.IdentityService.Application.Commands.RequestPasskeyRemoval;
using TurnBasedGame.IdentityService.Domain.Entities;

namespace TurnBasedGame.IdentityService.Application.Validation;

public sealed class RequestPasskeyRemovalCommandValidator : AbstractValidator<RequestPasskeyRemovalCommand>
{
    public RequestPasskeyRemovalCommandValidator() =>
        RuleFor(x => x.PasskeyId).NotEmpty().MaximumLength(Passkeys.MaxIdLength);
}
