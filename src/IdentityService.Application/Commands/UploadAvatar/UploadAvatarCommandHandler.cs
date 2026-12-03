using FluentValidation;
using FluentValidation.Results;
using MediatR;
using Platform.Shared.Caching;
using Platform.Shared.Kernel.Primitives;
using Platform.Shared.Storage;
using TurnBasedGame.IdentityService.Application.Avatars;
using TurnBasedGame.IdentityService.Application.Caching;
using TurnBasedGame.IdentityService.Domain.Errors;
using TurnBasedGame.IdentityService.Domain.Repositories;

namespace TurnBasedGame.IdentityService.Application.Commands.UploadAvatar;

public sealed class UploadAvatarCommandHandler(
    IPlayerProfileRepository repository,
    IAvatarImages avatarImages,
    IObjectStorageClient storage,
    ICacheEvictionCollector cacheEviction)
    : IRequestHandler<UploadAvatarCommand, AvatarUploaded>
{
    public async Task<AvatarUploaded> Handle(UploadAvatarCommand cmd, CancellationToken ct)
    {
        // Held before the profile is read: an upload of the same player at once waits, then replaces this one's version.
        await repository.HoldAvatarAsync(cmd.PlayerId, ct);
        var profile = await repository.GetByIdAsync(cmd.PlayerId, ct);
        if (profile is null)
        {
            var error = DomainErrors.PlayerProfile.NotFound(cmd.PlayerId);
            throw new DomainException(error.Code, error.Message, error.Parameters, error.Kind);
        }

        var result = avatarImages.Create(cmd.Content);
        var images = result.Images ?? throw Refused(result.Rejection);

        // Every image of the player goes first — the profile's version and any a failed upload left behind, which no
        // profile names — then the new version is written, before the commit. A failed commit leaves the profile on a
        // version whose images are gone (its avatar not found until the next upload) and its own images to the next
        // upload, which removes them; nothing stays for good.
        await storage.DeletePrefixAsync(IdentityStorage.Bucket, AvatarSizes.Folder(profile.Id), ct);
        foreach (var (size, bytes) in images.BySize)
        {
            await using var content = new MemoryStream(bytes);
            await storage.PutObjectAsync(IdentityStorage.Bucket, AvatarSizes.Key(profile.Id, images.Version, size), content, AvatarSizes.ContentType, ct);
        }

        profile.SetAvatar(images.Version);
        cacheEviction.Evict(PlayerCacheKeys.ById(profile.Id));

        return new AvatarUploaded(images.Version);
    }

    private static ValidationException Refused(AvatarRejection? rejection) => new(
    [
        rejection == AvatarRejection.TooLarge
            ? new ValidationFailure(UploadAvatarCommand.FileField,
                $"Avatar must be at most {AvatarSizes.MaxSourcePixels}x{AvatarSizes.MaxSourcePixels} pixels.")
            { ErrorCode = DomainErrors.Avatar.TooLargeCode }
            : new ValidationFailure(UploadAvatarCommand.FileField, "Avatar must be a JPEG, PNG or WebP image.")
            { ErrorCode = DomainErrors.Avatar.NotAnImageCode },
    ]);
}
