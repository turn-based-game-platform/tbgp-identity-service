using MediatR;
using Platform.Shared.Caching;
using Platform.Shared.Kernel.Primitives;
using Platform.Shared.Storage;
using TurnBasedGame.IdentityService.Application.Avatars;
using TurnBasedGame.IdentityService.Application.Caching;
using TurnBasedGame.IdentityService.Domain.Errors;
using TurnBasedGame.IdentityService.Domain.Repositories;

namespace TurnBasedGame.IdentityService.Application.Queries.GetAvatar;

public sealed class GetAvatarQueryHandler(IPlayerProfileRepository repository, IPlatformCache cache, IObjectStorageClient storage)
    : IRequestHandler<GetAvatarQuery, Result<Avatar>>
{
    public async Task<Result<Avatar>> Handle(GetAvatarQuery query, CancellationToken ct)
    {
        // The version is the profile's, read as /players/{id} reads it; it names the content, so a client holding it
        // needs nothing from the storage.
        var profile = await PublicProfiles.ReadAsync(cache, repository, query.PlayerId, ct);
        if (profile?.AvatarVersion is not { } version)
        {
            return DomainErrors.Avatar.NotFound(query.PlayerId);
        }

        if (query.HeldVersions.Contains(version))
        {
            return new Avatar(version, Image: null);
        }

        var image = await storage.GetObjectAsync(IdentityStorage.Bucket, AvatarSizes.Key(query.PlayerId, version, query.Size), ct);
        return image is null
            ? DomainErrors.Avatar.NotFound(query.PlayerId)
            : Result<Avatar>.Success(new Avatar(version, image));
    }
}
