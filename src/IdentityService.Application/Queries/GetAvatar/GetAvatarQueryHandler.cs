using MediatR;
using Platform.Shared.Kernel.Primitives;
using Platform.Shared.Storage;
using TurnBasedGame.IdentityService.Application.Avatars;
using TurnBasedGame.IdentityService.Domain.Errors;
using TurnBasedGame.IdentityService.Domain.Repositories;

namespace TurnBasedGame.IdentityService.Application.Queries.GetAvatar;

public sealed class GetAvatarQueryHandler(IPlayerProfileRepository repository, IObjectStorageClient storage)
    : IRequestHandler<GetAvatarQuery, Result<Avatar>>
{
    public async Task<Result<Avatar>> Handle(GetAvatarQuery query, CancellationToken ct)
    {
        var profile = await repository.GetPublicByIdAsync(query.PlayerId, ct);
        if (profile?.AvatarVersion is not { } version)
        {
            return DomainErrors.Avatar.NotFound(query.PlayerId);
        }

        var image = await storage.GetObjectAsync(IdentityStorage.Bucket, AvatarSizes.Key(profile.Id, version, query.Size), ct);
        return image is null
            ? DomainErrors.Avatar.NotFound(query.PlayerId)
            : Result<Avatar>.Success(new Avatar(image, version));
    }
}
