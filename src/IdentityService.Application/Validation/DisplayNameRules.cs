using FluentValidation;
using TurnBasedGame.IdentityService.Domain.Entities;
using TurnBasedGame.IdentityService.Domain.Errors;

namespace TurnBasedGame.IdentityService.Application.Validation;

/// <summary>
/// The display-name rule (<see cref="DisplayNames"/>) for a request's validator, on the name as it would be kept — a 400
/// under its field; no name, or a blank one, is valid: it clears the name.
/// </summary>
public static class DisplayNameRules
{
    public static IRuleBuilderOptions<T, string?> ValidDisplayName<T>(this IRuleBuilderInitial<T, string?> rule) =>
        rule.Cascade(CascadeMode.Stop)
            .Must(name => DisplayNames.Normalize(name) is not { Length: > DisplayNames.MaxLength })
            .WithErrorCode("Validation.MaximumLength")
            .WithMessage($"Display name must not exceed {DisplayNames.MaxLength} characters.")
            .Must(name => DisplayNames.Normalize(name) is not { } kept || DisplayNames.HasAllowedCharacters(kept))
            .WithErrorCode(DomainErrors.PlayerProfile.DisplayNameInvalidCode)
            .WithMessage(DomainErrors.PlayerProfile.DisplayNameInvalidMessage);
}
