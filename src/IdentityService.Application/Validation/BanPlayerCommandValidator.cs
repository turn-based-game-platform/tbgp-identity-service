using FluentValidation;
using TurnBasedGame.IdentityService.Application.Commands.BanPlayer;
using TurnBasedGame.IdentityService.Domain.Entities;

namespace TurnBasedGame.IdentityService.Application.Validation;

public sealed class BanPlayerCommandValidator : AbstractValidator<BanPlayerCommand>
{
    public BanPlayerCommandValidator()
    {
        RuleFor(x => x.Reason)
            .NotEmpty().WithMessage("Ban reason is required.")
            .MaximumLength(PlayerProfile.MaxBanReasonLength)
            .WithMessage($"Ban reason must not exceed {PlayerProfile.MaxBanReasonLength} characters.");
    }
}
