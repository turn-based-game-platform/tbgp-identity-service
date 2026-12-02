namespace TurnBasedGame.IdentityService.Application.Avatars;

/// <summary>
/// Turns an uploaded picture into the avatar's images: decoded from its content (never from the type the client
/// declared), refused when it is not a JPEG, PNG or WebP image or is larger than <see cref="AvatarSizes.MaxSourcePixels"/>
/// on a side (read from its header, before it is decoded), cut to a centred square and encoded again as WebP in every
/// size of <see cref="AvatarSizes.All"/> — so no metadata (a photo's location) and nothing embedded survives.
/// </summary>
public interface IAvatarImages
{
    AvatarImagesResult Create(Stream source);
}

/// <summary>The avatar's images, or why the picture was refused (<see cref="Images"/> is then null).</summary>
public sealed record AvatarImagesResult(AvatarImageSet? Images, AvatarRejection? Rejection);

/// <summary>Why a picture cannot be an avatar.</summary>
public enum AvatarRejection
{
    NotAnImage,
    TooLarge,
}

/// <summary>
/// One WebP image per size, and the version of the set: a short hash of its content — a new avatar is a new version,
/// and the same picture uploaded again is the same one.
/// </summary>
public sealed record AvatarImageSet(string Version, IReadOnlyDictionary<int, byte[]> BySize);

/// <summary>The sizes an avatar is kept in and the limits of an uploaded picture.</summary>
public static class AvatarSizes
{
    /// <summary>Square sizes in pixels: a chip, a list, a profile — twice their size on screen for dense displays.</summary>
    public static readonly IReadOnlyList<int> All = [64, 128, 256];

    /// <summary>The largest picture accepted, in bytes: the player app crops and shrinks it before sending (~50–150 KB).</summary>
    public const int MaxSourceBytes = 512 * 1024;

    /// <summary>The largest width or height accepted, in pixels: decoded, a picture takes width × height × 4 bytes.</summary>
    public const int MaxSourcePixels = 1024;

    /// <summary>The media type of every size: each is encoded anew as WebP.</summary>
    public const string ContentType = "image/webp";

    /// <summary>The object key of one size of an avatar.</summary>
    public static string Key(Guid playerId, string version, int size) => $"{Folder(playerId)}{version}/{size}.webp";

    /// <summary>The folder of a player's avatars, every version.</summary>
    public static string Folder(Guid playerId) => $"avatars/{playerId}/";
}
