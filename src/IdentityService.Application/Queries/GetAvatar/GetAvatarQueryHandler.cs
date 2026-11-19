using MediatR;
using Platform.Shared.Storage;
using TurnBasedGame.IdentityService.Application.Avatars;
using TurnBasedGame.IdentityService.Domain.Repositories;

namespace TurnBasedGame.IdentityService.Application.Queries.GetAvatar;

public sealed class GetAvatarQueryHandler(IPlayerProfileRepository repository, IObjectStorageClient storage)
    : IRequestHandler<GetAvatarQuery, Avatar?>
{
    public async Task<Avatar?> Handle(GetAvatarQuery query, CancellationToken ct)
    {
        var profile = await repository.GetPublicByIdAsync(query.PlayerId, ct);
        if (profile?.AvatarVersion is not { } version)
        {
            return null;
        }

        var image = await storage.GetObjectAsync(StorageBuckets.IdentityService, AvatarSizes.Key(profile.Id, version, query.Size), ct);
        return image is null ? null : new Avatar(image, version);
    }
}
