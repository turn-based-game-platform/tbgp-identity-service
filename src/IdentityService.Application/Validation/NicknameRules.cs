using FluentValidation;
using TurnBasedGame.IdentityService.Domain.Entities;
using TurnBasedGame.IdentityService.Domain.Errors;

namespace TurnBasedGame.IdentityService.Application.Validation;

/// <summary>
/// The nickname rule (<see cref="Nicknames"/>) for a request's validator — a 400 under its field, one problem at a time
/// (an empty nickname is not also reported as one of disallowed characters); a nickname kept for the platform is one.
/// </summary>
public static class NicknameRules
{
    public static IRuleBuilderOptions<T, string> ValidNickname<T>(this IRuleBuilderInitial<T, string> rule) =>
        rule.Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("Nickname is required.")
            .MinimumLength(Nicknames.MinLength).WithMessage($"Nickname must be at least {Nicknames.MinLength} characters.")
            .MaximumLength(Nicknames.MaxLength).WithMessage($"Nickname must not exceed {Nicknames.MaxLength} characters.")
            .Matches(Nicknames.Pattern)
            .WithErrorCode(DomainErrors.PlayerProfile.NicknameInvalidCode)
            .WithMessage(DomainErrors.PlayerProfile.NicknameInvalidMessage)
            .Must(nickname => !Nicknames.IsReserved(nickname))
            .WithErrorCode(DomainErrors.PlayerProfile.NicknameReservedCode)
            .WithMessage(DomainErrors.PlayerProfile.NicknameReservedMessage);
}
