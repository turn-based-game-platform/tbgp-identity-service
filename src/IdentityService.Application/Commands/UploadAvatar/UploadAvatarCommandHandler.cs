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

        foreach (var (size, bytes) in images.BySize)
        {
            await using var content = new MemoryStream(bytes);
            await storage.PutObjectAsync(IdentityStorage.Bucket, AvatarSizes.Key(profile.Id, images.Version, size), content, AvatarSizes.ContentType, ct);
        }

        // The previous version goes now, before the commit: a failed commit then leaves the profile on a version whose
        // images are gone — the player app shows the initials until the next upload — rather than old pictures kept for good.
        var previous = profile.AvatarVersion;
        if (previous is not null && previous != images.Version)
        {
            await storage.DeletePrefixAsync(IdentityStorage.Bucket, $"{AvatarSizes.Folder(profile.Id)}{previous}/", ct);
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
            { ErrorCode = "Avatar.TooLarge" }
            : new ValidationFailure(UploadAvatarCommand.FileField, "Avatar must be a JPEG, PNG or WebP image.")
            { ErrorCode = "Avatar.NotAnImage" },
    ]);
}
