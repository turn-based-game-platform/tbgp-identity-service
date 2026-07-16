using MediatR;
using Platform.Shared.Storage;
using TurnBasedGame.IdentityService.Domain.Errors;
using TurnBasedGame.IdentityService.Domain.Repositories;

namespace TurnBasedGame.IdentityService.Application.Commands.UploadAvatar;

public sealed class UploadAvatarCommandHandler(
    IPlayerProfileRepository repository,
    IObjectStorageClient storage)
    : IRequestHandler<UploadAvatarCommand, string>
{
    public async Task<string> Handle(UploadAvatarCommand cmd, CancellationToken ct)
    {
        var profile = await repository.GetByUserIdAsync(cmd.PlayerId, ct).ConfigureAwait(false);
        if (profile is null)
            throw new InvalidOperationException($"Player profile for user '{cmd.PlayerId}' not found.");

        var objectKey = $"{StorageFolders.Avatars}/{profile.Id}/{cmd.FileName}";
        await storage.PutObjectAsync(StorageBuckets.IdentityService, objectKey, cmd.Content, cmd.ContentType, ct).ConfigureAwait(false);

        profile.SetAvatar(objectKey);
        return objectKey;
    }
}
