using MediatR;
using Platform.Shared.Kernel.Abstractions;

namespace TurnBasedGame.IdentityService.Application.Commands.UploadAvatar;

/// <summary>A player's new avatar: the picture as uploaded, turned into its images by the handler.</summary>
public sealed record UploadAvatarCommand(Guid PlayerId, Stream Content)
    : IRequest<AvatarUploaded>, ICommand<AvatarUploaded>
{
    /// <summary>
    /// The multipart form field the avatar arrives in. Every problem with the avatar (missing, too large, not an image)
    /// is reported under this field, so the client binds it to its file input.
    /// </summary>
    public const string FileField = "file";
}

/// <summary>The avatar just uploaded.</summary>
/// <param name="AvatarVersion">The version of its images: the <c>v</c> of the avatar's address.</param>
public sealed record AvatarUploaded(string AvatarVersion);
