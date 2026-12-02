using System.Globalization;
using System.Text.Json;
using FluentAssertions;
using NUnit.Framework;
using Platform.Shared.Testing;
using TurnBasedGame.IdentityService.Application.Avatars;
using TurnBasedGame.IdentityService.Domain.Entities;

namespace TurnBasedGame.IdentityService.Integration.Tests;

/// <summary>
/// The API document says what every route answers — its success's type and each error as the platform's problem — and the
/// rules of the fields a request body carries, so a client's types and its checks come from it whole. The account pages
/// are forms of this service, not the API: the document leaves them out.
/// </summary>
[TestFixture]
public sealed class ApiDocumentTests : IdentityIntegrationTestBase
{
    // The refusals each route's handler, domain or the email provider may answer; the platform's own — 400, 401, 403 of a
    // policy, 413, 415, 429, 503 — it adds by what the route is.
    private static readonly Dictionary<string, int[]> DomainRefusals = new()
    {
        ["GET /players/me"] = [404],
        ["GET /players/{id}"] = [404],
        ["PUT /players/me/avatar"] = [400, 404, 413, 415],
        ["GET /players/{id}/avatar"] = [404],
        ["PUT /players/me/nickname"] = [404, 409, 422],
        ["PUT /players/me/display-name"] = [404, 422],
        ["DELETE /accounts/me"] = [404, 409],
        ["POST /admin/accounts/{id}/ban"] = [403, 404, 409],
        ["POST /admin/accounts/{id}/unban"] = [404, 409],
        ["POST /admin/accounts/{id}/deactivate"] = [403, 404, 409],
        ["POST /admin/accounts/{id}/reactivate"] = [404, 409],
        ["POST /admin/accounts/{id}/grant-admin"] = [404, 409],
        ["POST /admin/accounts/{id}/revoke-admin"] = [404, 409],
        ["GET /admin/email-templates"] = [422, 502],
        ["GET /admin/email-templates/{id}"] = [404, 422, 502],
        ["POST /admin/email-templates"] = [422, 502],
        ["PATCH /admin/email-templates/{id}"] = [404, 422, 502],
        ["DELETE /admin/email-templates/{id}"] = [404, 422, 502],
        ["POST /admin/email-templates/{id}/publish"] = [404, 422, 502],
    };

    private JsonElement _document;

    [OneTimeSetUp]
    public async Task ReadTheDocument() => _document = await ApiDocumentChecks.ReadAsync(CreateClient());

    /// <summary>
    /// What the platform's check says of the avatar's image, which it cannot tell from a missing body: it reads a success's
    /// JSON body only. The image's own answer is asserted apart.
    /// </summary>
    private const string TheAvatarsImage = "GET /players/{id}/avatar 200: a success that names no body — 204 says there is none";

    [Test]
    public void TheDocument_ShouldNameEveryAnswer() =>
        ApiDocumentChecks.ProblemsOf(_document).Where(problem => problem != TheAvatarsImage).ShouldBeNone();

    [Test]
    public void EveryRoute_ShouldDeclareTheRefusalsOfItsDomain()
    {
        var paths = _document.GetProperty("paths");

        DomainRefusals
            .SelectMany(route => route.Value
                .Where(status => !Answers(paths, route.Key).Contains(status.ToString(CultureInfo.InvariantCulture)))
                .Select(status => $"{route.Key}: no {status}"))
            .ShouldBeNone();
    }

    [Test]
    public void TheAvatar_ShouldBeAnsweredAsItsImage()
    {
        var image = _document.GetProperty("paths").GetProperty("/players/{id}/avatar").GetProperty("get")
            .GetProperty("responses").GetProperty("200").GetProperty("content");

        image.EnumerateObject().Select(media => media.Name).Should().Equal(AvatarSizes.ContentType);
        ApiDocumentChecks.ProblemsOf(_document).Should().Contain(
            TheAvatarsImage, "the check reads a JSON body only — once it knows an image, the exception above goes");
    }

    [Test]
    public void TheDocument_ShouldLeaveTheAccountPagesOut()
    {
        var paths = _document.GetProperty("paths").EnumerateObject().Select(path => path.Name).ToList();

        paths.Should().NotContain(path => path == "/login" || path == "/register" || path.StartsWith("/account/", StringComparison.Ordinal));
    }

    [Test]
    public void ANicknamesSchema_ShouldCarryItsRule()
    {
        var nickname = Property("UpdateNicknameRequest", "nickname");

        nickname.GetProperty("minLength").GetInt32().Should().Be(Nicknames.MinLength);
        nickname.GetProperty("maxLength").GetInt32().Should().Be(Nicknames.MaxLength);
        nickname.GetProperty("pattern").GetString().Should().Be(Nicknames.PortablePattern);
    }

    [Test]
    public void ADisplayNamesSchema_ShouldCarryItsLength() =>
        Property("UpdateDisplayNameRequest", "displayName").GetProperty("maxLength").GetInt32().Should().Be(DisplayNames.MaxLength);

    [Test]
    public void ABanReasonsSchema_ShouldCarryItsLength()
    {
        var reason = Property("BanPlayerRequest", "reason");

        reason.GetProperty("minLength").GetInt32().Should().Be(1);
        reason.GetProperty("maxLength").GetInt32().Should().Be(PlayerProfile.MaxBanReasonLength);
    }

    private JsonElement Property(string schema, string property) =>
        _document.GetProperty("components").GetProperty("schemas").GetProperty(schema).GetProperty("properties").GetProperty(property);

    // The statuses an operation answers, by its method and path as the document names them ("PUT /players/me/nickname").
    private static List<string> Answers(JsonElement paths, string route)
    {
        var separator = route.IndexOf(' ', StringComparison.Ordinal);
        var (method, path) = (route[..separator], route[(separator + 1)..]);
        return paths.TryGetProperty(path, out var item)
            ? [.. item.EnumerateObject()
                .Where(operation => operation.Name.Equals(method, StringComparison.OrdinalIgnoreCase))
                .SelectMany(operation => operation.Value.GetProperty("responses").EnumerateObject())
                .Select(answer => answer.Name)]
            : [];
    }
}
