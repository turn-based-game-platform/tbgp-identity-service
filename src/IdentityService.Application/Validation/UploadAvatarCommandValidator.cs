using FluentValidation;
using TurnBasedGame.IdentityService.Application.Commands.UploadAvatar;

namespace TurnBasedGame.IdentityService.Application.Validation;

public sealed class UploadAvatarCommandValidator : AbstractValidator<UploadAvatarCommand>
{
    private static readonly string[] AllowedContentTypes = ["image/jpeg", "image/png"];

    public UploadAvatarCommandValidator()
    {
        // Both rules describe the uploaded file, so both are reported under the form field the client sent.
        RuleFor(x => x.ContentType)
            .Must(ct => AllowedContentTypes.Contains(ct))
            .WithMessage("Avatar must be JPEG or PNG.")
            .OverridePropertyName(UploadAvatarCommand.FileField);

        RuleFor(x => x.Content)
            .Must(s => s.Length <= 2 * 1024 * 1024)
            .WithMessage("Avatar must not exceed 2 MB.")
            .OverridePropertyName(UploadAvatarCommand.FileField);
    }
}
