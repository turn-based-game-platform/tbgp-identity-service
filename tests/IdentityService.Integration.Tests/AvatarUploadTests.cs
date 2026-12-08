using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using Platform.Shared.Storage;
using Platform.Shared.Testing;
using SkiaSharp;
using TurnBasedGame.IdentityService.Application.Avatars;
using TurnBasedGame.IdentityService.Domain.Errors;
using TurnBasedGame.IdentityService.Infrastructure.Data;

namespace TurnBasedGame.IdentityService.Integration.Tests;

/// <summary>
/// The avatar on the real object storage: a picture becomes three WebP sizes read back through the service, cached for
/// good under their version, with nothing of the source kept; a new picture replaces the old one; every problem with an
/// upload is the platform validation error under the form field the client sent (<c>file</c>), and a request that is
/// not a form is a 415.
/// </summary>
[TestFixture]
public sealed class AvatarUploadTests : IdentityIntegrationTestBase
{
    [Test]
    public async Task Upload_ThenRead_ShouldServeEverySizeAsWebP_CachedForGood_WithoutTheSourcesMetadata()
    {
        TestLog.Arrange("a signed-in player and a photo carrying a location in its EXIF");
        var (client, token) = await SignedInPlayerAsync();
        var photo = WithExif(Jpeg(300, 200, SKColors.SteelBlue), "GPSMARKER-48.8584N");

        TestLog.Act("upload it, then read every size at the version the profile names");
        var version = await UploadOkAsync(client, token, photo);
        var profile = await MyProfileAsync(client, token);

        TestLog.Assert("the profile names the version; each size is a square WebP, kept for good, without the EXIF");
        profile.GetProperty("avatarVersion").GetString().Should().Be(version);
        foreach (var size in AvatarSizes.All)
        {
            using var response = await client.SendAsync(Bearer(HttpMethod.Get, $"/players/{profile.GetProperty("id")}/avatar?size={size}&v={version}", token));
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            response.Content.Headers.ContentType!.MediaType.Should().Be("image/webp");
            response.Headers.CacheControl!.ToString().Should().Contain("immutable");
            response.Headers.ETag!.Tag.Should().Be($"\"{version}\"", "the version names the content, whatever its size");
            response.Headers.GetValues("X-Content-Type-Options").Should().Equal("nosniff");
            var bytes = await response.Content.ReadAsByteArrayAsync();
            using var codec = SKCodec.Create(new SKMemoryStream(bytes));
            codec.EncodedFormat.Should().Be(SKEncodedImageFormat.Webp);
            (codec.Info.Width, codec.Info.Height).Should().Be((size, size));
            Encoding.ASCII.GetString(bytes).Should().NotContain("GPSMARKER");
        }
    }

    [Test]
    public async Task ANewAvatar_ShouldReplaceTheOld_AndTheOldVersionShouldServeTheCurrentOneUncached()
    {
        TestLog.Arrange("a player with an avatar");
        var (client, token) = await SignedInPlayerAsync();
        var first = await UploadOkAsync(client, token, Jpeg(200, 200, SKColors.Orange));
        var profileId = Guid.Parse((await MyProfileAsync(client, token)).GetProperty("id").GetString()!);

        TestLog.Act("upload another picture, then ask for the first version");
        var second = await UploadOkAsync(client, token, Jpeg(200, 200, SKColors.Purple));
        using var stale = await client.SendAsync(Bearer(HttpMethod.Get, $"/players/{profileId}/avatar?size=64&v={first}", token));

        TestLog.Assert("a new version; the old images are gone from the storage; the old address gets the current image, checked each time");
        second.Should().NotBe(first);
        var storage = Factory.Services.GetRequiredService<IObjectStorageClient>();
        (await storage.ObjectExistsAsync(IdentityStorage.Bucket, AvatarSizes.Key(profileId, first, 64))).Should().BeFalse();
        (await storage.ObjectExistsAsync(IdentityStorage.Bucket, AvatarSizes.Key(profileId, second, 64))).Should().BeTrue();
        stale.StatusCode.Should().Be(HttpStatusCode.OK);
        stale.Headers.CacheControl!.NoCache.Should().BeTrue();
    }

    [Test]
    public async Task UploadsAtOnce_ShouldAllSucceed_LeavingOnlyTheCurrentVersionInTheStorage()
    {
        TestLog.Arrange("a player with an avatar");
        var (client, token) = await SignedInPlayerAsync();
        var first = await UploadOkAsync(client, token, Jpeg(200, 200, SKColors.Orange));
        var profileId = Guid.Parse((await MyProfileAsync(client, token)).GetProperty("id").GetString()!);

        TestLog.Act("three other pictures uploaded at once");
        var uploads = await Task.WhenAll(new[] { SKColors.Teal, SKColors.Crimson, SKColors.Gold }
            .Select(color => UploadAsync(client, token, Form(Jpeg(200, 200, color), "image/jpeg"))));

        TestLog.Assert("each done, one after the other; the storage keeps the profile's version alone");
        var versions = new List<string> { first };
        foreach (var upload in uploads)
        {
            upload.StatusCode.Should().Be(HttpStatusCode.OK, await upload.Content.ReadAsStringAsync());
            versions.Add((await upload.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("avatarVersion").GetString()!);
        }

        var current = (await MyProfileAsync(client, token)).GetProperty("avatarVersion").GetString()!;
        versions.Should().Contain(current);
        var storage = Factory.Services.GetRequiredService<IObjectStorageClient>();
        foreach (var version in versions.Distinct())
        {
            foreach (var size in AvatarSizes.All)
            {
                (await storage.ObjectExistsAsync(IdentityStorage.Bucket, AvatarSizes.Key(profileId, version, size)))
                    .Should().Be(version == current, $"version {version} at {size} is kept only while it is the profile's");
            }
        }
    }

    [Test]
    public async Task ImagesNoProfileNames_ShouldGoWithTheNextUpload()
    {
        TestLog.Arrange("a player with an avatar, and the images of a version no profile names — what a failed commit leaves");
        var (client, token) = await SignedInPlayerAsync();
        await UploadOkAsync(client, token, Jpeg(200, 200, SKColors.Orange));
        var profileId = Guid.Parse((await MyProfileAsync(client, token)).GetProperty("id").GetString()!);
        var storage = Factory.Services.GetRequiredService<IObjectStorageClient>();
        var orphan = AvatarSizes.Key(profileId, "left-behind", 64);
        using (var content = new MemoryStream(Jpeg(64, 64, SKColors.Gray)))
        {
            await storage.PutObjectAsync(IdentityStorage.Bucket, orphan, content, AvatarSizes.ContentType);
        }

        TestLog.Act("the next upload");
        var next = await UploadOkAsync(client, token, Jpeg(200, 200, SKColors.Navy));

        TestLog.Assert("the images no profile named are gone; the new version's are there");
        (await storage.ObjectExistsAsync(IdentityStorage.Bucket, orphan)).Should().BeFalse();
        (await storage.ObjectExistsAsync(IdentityStorage.Bucket, AvatarSizes.Key(profileId, next, 64))).Should().BeTrue();
    }

    [Test]
    public async Task TheSamePictureAgain_ShouldKeepItsImages()
    {
        TestLog.Arrange("a player with an avatar");
        var (client, token) = await SignedInPlayerAsync();
        var picture = Jpeg(200, 200, SKColors.Coral);
        var version = await UploadOkAsync(client, token, picture);
        var profileId = Guid.Parse((await MyProfileAsync(client, token)).GetProperty("id").GetString()!);

        TestLog.Act("the same picture uploaded again");
        var again = await UploadOkAsync(client, token, picture);

        TestLog.Assert("the same version, its images kept");
        again.Should().Be(version);
        var storage = Factory.Services.GetRequiredService<IObjectStorageClient>();
        foreach (var size in AvatarSizes.All)
        {
            (await storage.ObjectExistsAsync(IdentityStorage.Bucket, AvatarSizes.Key(profileId, version, size))).Should().BeTrue();
        }
    }

    [Test]
    public async Task ARevalidationAtTheCurrentVersion_ShouldBeA304_WithoutReadingTheStorage()
    {
        TestLog.Arrange("a player with an avatar, its images then gone from the storage");
        var (client, token) = await SignedInPlayerAsync();
        var version = await UploadOkAsync(client, token, Jpeg(200, 200, SKColors.Olive));
        var profileId = Guid.Parse((await MyProfileAsync(client, token)).GetProperty("id").GetString()!);
        await Factory.Services.GetRequiredService<IObjectStorageClient>()
            .DeletePrefixAsync(IdentityStorage.Bucket, AvatarSizes.Folder(profileId));

        TestLog.Act("the browser asks again, naming the version it holds");
        using var response = await client.SendAsync(Revalidation(profileId, token, version));

        TestLog.Assert("304 and the version's tag: the profile names the version, the storage is not asked");
        response.StatusCode.Should().Be(HttpStatusCode.NotModified);
        response.Headers.ETag!.Tag.Should().Be($"\"{version}\"");
    }

    [Test]
    public async Task TheAvatarsVersion_ShouldBeReadThroughTheProfilesCache()
    {
        TestLog.Arrange("a player with an avatar, its profile read (and cached); then its version changed past the cache");
        var (client, token) = await SignedInPlayerAsync();
        var version = await UploadOkAsync(client, token, Jpeg(200, 200, SKColors.Navy));
        var profileId = Guid.Parse((await MyProfileAsync(client, token)).GetProperty("id").GetString()!);
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
            db.PlayerProfiles.Single(profile => profile.Id == profileId).SetAvatar("changed-past-the-cache");
            await db.SaveChangesAsync();
        }

        TestLog.Act("the browser asks again, naming the version it holds");
        using var response = await client.SendAsync(Revalidation(profileId, token, version));

        TestLog.Assert("304: the version came from the cached profile, not from a read of the database");
        response.StatusCode.Should().Be(HttpStatusCode.NotModified);
    }

    [Test]
    public async Task AvatarOfAPlayerWithoutOne_ShouldBe404()
    {
        var (client, token) = await SignedInPlayerAsync();
        var profileId = (await MyProfileAsync(client, token)).GetProperty("id").GetString();

        using var response = await client.SendAsync(Bearer(HttpMethod.Get, $"/players/{profileId}/avatar?size=64", token));

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Test]
    public async Task AvatarOfASizeNotKept_ShouldBeAValidationErrorOnSize()
    {
        var (client, token) = await SignedInPlayerAsync();
        var profileId = (await MyProfileAsync(client, token)).GetProperty("id").GetString();

        using var response = await client.SendAsync(Bearer(HttpMethod.Get, $"/players/{profileId}/avatar?size=100", token));

        (await SingleErrorAsync(response)).GetProperty("field").GetString().Should().Be("size");
    }

    [Test]
    public async Task MissingFile_ShouldBeAValidationErrorOnTheFileField()
    {
        var (client, token) = await SignedInPlayerAsync();
        var form = new MultipartFormDataContent { { new StringContent("x"), "other" } };

        var response = await UploadAsync(client, token, form);

        var error = await SingleErrorAsync(response);
        error.GetProperty("field").GetString().Should().Be("file");
        error.GetProperty("code").GetString().Should().Be("Validation.NotEmpty");
    }

    [Test]
    public async Task SomethingThatIsNotAnImage_ShouldBeRefused_WhateverTypeItClaims()
    {
        var (client, token) = await SignedInPlayerAsync();

        var response = await UploadAsync(client, token, Form("<svg onload=alert(1)>"u8.ToArray(), "image/png"));

        var error = await SingleErrorAsync(response);
        error.GetProperty("field").GetString().Should().Be("file");
        error.GetProperty("code").GetString().Should().Be(DomainErrors.Avatar.NotAnImageCode);
        error.GetProperty("message").GetString().Should().Be("Avatar must be a JPEG, PNG or WebP image.");
    }

    [Test]
    public async Task APictureOfTooManyPixels_ShouldBeRefused_BeforeItIsDecoded()
    {
        var (client, token) = await SignedInPlayerAsync();
        var wide = Png(AvatarSizes.MaxSourcePixels + 1, 64);

        var response = await UploadAsync(client, token, Form(wide, "image/png"));

        var error = await SingleErrorAsync(response);
        error.GetProperty("field").GetString().Should().Be("file");
        error.GetProperty("code").GetString().Should().Be(DomainErrors.Avatar.TooLargeCode);
        error.GetProperty("message").GetString()
            .Should().Be($"Avatar must be at most {AvatarSizes.MaxSourcePixels}x{AvatarSizes.MaxSourcePixels} pixels.");
    }

    [Test]
    public async Task AFileOverTheLimit_ShouldBeRefused()
    {
        var (client, token) = await SignedInPlayerAsync();

        var response = await UploadAsync(client, token, Form(new byte[AvatarSizes.MaxSourceBytes + 1], "image/jpeg"));

        (await SingleErrorAsync(response)).GetProperty("message").GetString().Should().Be("Avatar must not exceed 512 KB.");
    }

    [Test]
    public async Task NotAForm_ShouldBe415()
    {
        var (client, token) = await SignedInPlayerAsync();

        var response = await UploadAsync(client, token, JsonContent.Create(new { file = "x" }));

        await response.ShouldBeProblemAsync(HttpStatusCode.UnsupportedMediaType, "General.UnsupportedMediaType");
    }

    private async Task<(HttpClient Client, string Token)> SignedInPlayerAsync()
    {
        var client = CreateClient();
        return (client, await RegisterConfirmAndGetTokenAsync(client, UniqueEmail("avatar")));
    }

    private static async Task<string> UploadOkAsync(HttpClient client, string token, byte[] picture)
    {
        using var response = await UploadAsync(client, token, Form(picture, "image/jpeg"));
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("avatarVersion").GetString()!;
    }

    private static async Task<JsonElement> MyProfileAsync(HttpClient client, string token)
    {
        using var response = await client.SendAsync(Bearer(HttpMethod.Get, "/players/me", token));
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static Task<HttpResponseMessage> UploadAsync(HttpClient client, string token, HttpContent content)
    {
        var request = Bearer(HttpMethod.Put, "/players/me/avatar", token);
        request.Content = content;
        return client.SendAsync(request);
    }

    /// <summary>A read of the avatar's 64-pixel size without a version in its address, the browser holding <paramref name="version"/>.</summary>
    private static HttpRequestMessage Revalidation(Guid profileId, string token, string version)
    {
        var request = Bearer(HttpMethod.Get, $"/players/{profileId}/avatar?size=64", token);
        request.Headers.IfNoneMatch.Add(new EntityTagHeaderValue($"\"{version}\""));
        return request;
    }

    private static MultipartFormDataContent Form(byte[] bytes, string contentType)
    {
        var file = new ByteArrayContent(bytes) { Headers = { ContentType = new MediaTypeHeaderValue(contentType) } };
        return new MultipartFormDataContent { { file, "file", "avatar" } };
    }

    private static async Task<JsonElement> SingleErrorAsync(HttpResponseMessage response) =>
        (await response.ShouldBeProblemAsync(HttpStatusCode.BadRequest, "General.Validation"))
            .GetProperty("errors").EnumerateArray().Single();

    private static byte[] Jpeg(int width, int height, SKColor color) => Encode(width, height, color, SKEncodedImageFormat.Jpeg);

    private static byte[] Png(int width, int height) => Encode(width, height, SKColors.Gray, SKEncodedImageFormat.Png);

    private static byte[] Encode(int width, int height, SKColor color, SKEncodedImageFormat format)
    {
        using var surface = SKSurface.Create(new SKImageInfo(width, height));
        surface.Canvas.Clear(color);
        using var image = surface.Snapshot();
        using var data = image.Encode(format, 90);
        return data.ToArray();
    }

    // An APP1 "Exif" segment right after the JPEG's start: a minimal TIFF header followed by the marker text.
    private static byte[] WithExif(byte[] jpeg, string marker)
    {
        var payload = Encoding.ASCII.GetBytes("Exif\0\0").Concat(new byte[] { 0x4D, 0x4D, 0x00, 0x2A, 0, 0, 0, 8 })
            .Concat(Encoding.ASCII.GetBytes(marker)).ToArray();
        var length = payload.Length + 2;
        byte[] segment = [0xFF, 0xE1, (byte)(length >> 8), (byte)length, .. payload];
        return [.. jpeg.Take(2), .. segment, .. jpeg.Skip(2)];
    }
}
