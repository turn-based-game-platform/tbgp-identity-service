using FluentValidation;
using TurnBasedGame.IdentityService.Application.Avatars;
using TurnBasedGame.IdentityService.Application.Commands.UploadAvatar;

namespace TurnBasedGame.IdentityService.Application.Validation;

public sealed class UploadAvatarCommandValidator : AbstractValidator<UploadAvatarCommand>
{
    public UploadAvatarCommandValidator()
    {
        // The size only: what the picture is, is read from its content by the handler (the client's type is not trusted).
        RuleFor(x => x.Content)
            .Must(s => s.Length <= AvatarSizes.MaxSourceBytes)
            .WithMessage($"Avatar must not exceed {AvatarSizes.MaxSourceBytes / 1024} KB.")
            .OverridePropertyName(UploadAvatarCommand.FileField);
    }
}
