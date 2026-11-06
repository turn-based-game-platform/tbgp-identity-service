using FluentValidation;
using TurnBasedGame.IdentityService.Domain.Entities;
using TurnBasedGame.IdentityService.Domain.Errors;

namespace TurnBasedGame.IdentityService.Application.Validation;

/// <summary>
/// The display-name rule (<see cref="DisplayNames"/>) for a request's validator — a 400 under its field, one problem at
/// a time (an empty name is not also reported as one of disallowed characters).
/// </summary>
public static class DisplayNameRules
{
    public static IRuleBuilderOptions<T, string> ValidDisplayName<T>(this IRuleBuilderInitial<T, string> rule) =>
        rule.Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("Display name is required.")
            .MinimumLength(DisplayNames.MinLength).WithMessage($"Display name must be at least {DisplayNames.MinLength} characters.")
            .MaximumLength(DisplayNames.MaxLength).WithMessage($"Display name must not exceed {DisplayNames.MaxLength} characters.")
            .Matches(DisplayNames.Pattern)
            .WithErrorCode(DomainErrors.PlayerProfile.DisplayNameInvalidCode)
            .WithMessage(DomainErrors.PlayerProfile.DisplayNameInvalidMessage);
}
