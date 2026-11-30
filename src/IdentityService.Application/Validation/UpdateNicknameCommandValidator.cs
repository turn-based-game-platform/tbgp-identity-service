using FluentValidation;
using TurnBasedGame.IdentityService.Application.Commands.UpdateNickname;

namespace TurnBasedGame.IdentityService.Application.Validation;

public sealed class UpdateNicknameCommandValidator : AbstractValidator<UpdateNicknameCommand>
{
    public UpdateNicknameCommandValidator()
    {
        RuleFor(x => x.Nickname).ValidNickname();
    }
}
