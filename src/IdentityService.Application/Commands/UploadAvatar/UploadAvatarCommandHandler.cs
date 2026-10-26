using MediatR;
using Platform.Shared.Caching;
using Platform.Shared.Kernel.Primitives;
using Platform.Shared.Storage;
using TurnBasedGame.IdentityService.Application.Caching;
using TurnBasedGame.IdentityService.Domain.Errors;
using TurnBasedGame.IdentityService.Domain.Repositories;

namespace TurnBasedGame.IdentityService.Application.Commands.UploadAvatar;

public sealed class UploadAvatarCommandHandler(
    IPlayerProfileRepository repository,
    IObjectStorageClient storage,
    ICacheEvictionCollector cacheEviction)
    : IRequestHandler<UploadAvatarCommand, string>
{
    public async Task<string> Handle(UploadAvatarCommand cmd, CancellationToken ct)
    {
        var profile = await repository.GetByUserIdAsync(cmd.PlayerId, ct);
        if (profile is null)
        {
            var error = DomainErrors.PlayerProfile.NotFoundByUserId(cmd.PlayerId);
            throw new DomainException(error.Code, error.Message, error.Parameters, error.Kind);
        }

        var objectKey = $"{StorageFolders.Avatars}/{profile.Id}/{cmd.FileName}";
        await storage.PutObjectAsync(StorageBuckets.IdentityService, objectKey, cmd.Content, cmd.ContentType, ct);

        profile.SetAvatar(objectKey);
        cacheEviction.Evict(PlayerCacheKeys.ById(profile.Id));
        cacheEviction.Evict(PlayerCacheKeys.ByUser(profile.UserId));

        return objectKey;
    }
}
