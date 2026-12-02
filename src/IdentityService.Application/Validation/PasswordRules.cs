using FluentValidation;
using TurnBasedGame.IdentityService.Domain.Entities;
using TurnBasedGame.IdentityService.Domain.Errors;

namespace TurnBasedGame.IdentityService.Application.Validation;

/// <summary>
/// The password rule (<see cref="Passwords"/>) for a request's validator — a 400 under its field, one problem at a time:
/// its length, then whether it is obvious, then whether it holds the account's own name. A request that carries no names
/// — a new password for an existing account — leaves them to its handler, which reads them from the account.
/// </summary>
public static class PasswordRules
{
    /// <summary>The password's length, then whether it is obvious.</summary>
    public static IRuleBuilderOptions<T, string> ValidPassword<T>(this IRuleBuilderInitial<T, string> rule) =>
        rule.Cascade(CascadeMode.Stop)
            .NotEmpty()
            .MinimumLength(Passwords.MinLength)
            .MaximumLength(Passwords.MaxLength)
            .Must(password => !Passwords.IsObvious(password))
            .WithErrorCode(DomainErrors.Account.PasswordObviousCode)
            .WithMessage(DomainErrors.Account.PasswordObviousMessage);

    /// <summary>The password's length, whether it is obvious, then whether it holds the names the request carries.</summary>
    public static IRuleBuilderOptions<T, string> ValidPassword<T>(
        this IRuleBuilderInitial<T, string> rule, Func<T, string?> email, Func<T, string?> nickname) =>
        rule.ValidPassword()
            .Must((request, password) => !Passwords.HoldsTheAccountsName(password, email(request), nickname(request)))
            .WithErrorCode(DomainErrors.Account.PasswordHoldsNameCode)
            .WithMessage(DomainErrors.Account.PasswordHoldsNameMessage);
}
