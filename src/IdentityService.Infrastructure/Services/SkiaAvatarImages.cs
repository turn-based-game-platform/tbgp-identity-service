using System.Security.Cryptography;
using SkiaSharp;
using TurnBasedGame.IdentityService.Application.Avatars;

namespace TurnBasedGame.IdentityService.Infrastructure.Services;

/// <summary>
/// <see cref="IAvatarImages"/> on Skia: the format is the one the content's header names, its dimensions are read from
/// that header before anything is decoded, and every image is drawn and encoded anew — none of the source's bytes
/// (metadata, anything embedded) reaches an avatar.
/// </summary>
public sealed class SkiaAvatarImages : IAvatarImages
{
    private const int WebPQuality = 80;

    private static readonly SKEncodedImageFormat[] Accepted =
        [SKEncodedImageFormat.Jpeg, SKEncodedImageFormat.Png, SKEncodedImageFormat.Webp];

    public AvatarImagesResult Create(Stream source)
    {
        using var data = SKData.Create(source);
        using var codec = data is null ? null : SKCodec.Create(data);
        if (codec is null || !Accepted.Contains(codec.EncodedFormat))
        {
            return new AvatarImagesResult(null, AvatarRejection.NotAnImage);
        }

        if (codec.Info.Width > AvatarSizes.MaxSourcePixels || codec.Info.Height > AvatarSizes.MaxSourcePixels)
        {
            return new AvatarImagesResult(null, AvatarRejection.TooLarge);
        }

        using var decoded = SKBitmap.Decode(codec);
        if (decoded is null)
        {
            return new AvatarImagesResult(null, AvatarRejection.NotAnImage);
        }

        var side = Math.Min(decoded.Width, decoded.Height);
        using var square = new SKBitmap(side, side);
        decoded.ExtractSubset(square, SKRectI.Create((decoded.Width - side) / 2, (decoded.Height - side) / 2, side, side));

        var bySize = new Dictionary<int, byte[]>();
        foreach (var size in AvatarSizes.All)
        {
            using var resized = square.Resize(new SKImageInfo(size, size), new SKSamplingOptions(SKCubicResampler.Mitchell));
            using var image = SKImage.FromBitmap(resized);
            using var encoded = image.Encode(SKEncodedImageFormat.Webp, WebPQuality);
            bySize[size] = encoded.ToArray();
        }

        var version = Convert.ToHexStringLower(SHA256.HashData(bySize[AvatarSizes.All[^1]]))[..16];
        return new AvatarImagesResult(new AvatarImageSet(version, bySize), null);
    }
}
