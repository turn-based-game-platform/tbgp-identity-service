using MediatR;
using Platform.Shared.Kernel.Abstractions;

namespace TurnBasedGame.IdentityService.Application.Commands.UploadAvatar;

public sealed record UploadAvatarCommand(Guid PlayerId, Stream Content, string ContentType, string FileName)
    : IRequest<string>, ICommand<string>
{
    /// <summary>
    /// The multipart form field the avatar arrives in. Every problem with the avatar (missing, wrong type,
    /// too large) is reported under this field, so the client binds it to its file input.
    /// </summary>
    public const string FileField = "file";
}
