using System.Text.Json;
using FluentAssertions;
using NUnit.Framework;
using Platform.Shared.Kernel.Primitives;
using Platform.Shared.Testing;
using TurnBasedGame.IdentityService.Api.Endpoints;
using TurnBasedGame.IdentityService.Application.Avatars;
using TurnBasedGame.IdentityService.Domain.Entities;
using Errors = TurnBasedGame.IdentityService.Domain.Errors.DomainErrors;

namespace TurnBasedGame.IdentityService.Integration.Tests;

/// <summary>
/// The API document says what every route answers — its success's type and each error as the platform's problem — and the
/// rules of the fields a request body carries, so a client's types and its checks come from it whole. The account pages
/// are forms of this service, not the API: the document leaves them out.
/// </summary>
[TestFixture]
public sealed class ApiDocumentTests : IdentityIntegrationTestBase
{
    // The refusals each route's handler, domain or the email provider may answer, by their codes: 404 a profile, an avatar
    // or a template that is missing or not the caller's to see, 403 an action on an admin or the owner, 409 a state that
    // refuses it or a concurrent write of the same profile, 422 and 502 the provider's refusal and failure. The platform's
    // own — 400, 401, 403 of a policy, 413, 415, 429, 503 — it adds by what the route is; the avatar's upload reads its
    // form itself, so it names its 400, 413 and 415.
    private static readonly (int Status, string Code)[] TheProvidersAnswers =
        [(422, EmailTemplateErrors.Rejected), (502, PlatformErrorCodes.UpstreamFailure)];

    private static readonly (int Status, string Code)[] ATemplatesAnswers =
        [(404, EmailTemplateErrors.NotFound), .. TheProvidersAnswers];

    private static readonly Dictionary<string, (int Status, string Code)[]> DomainRefusals = new()
    {
        ["GET /players/me"] = [(404, Errors.PlayerProfile.NotFoundCode)],
        ["GET /players/{id}"] = [(404, Errors.PlayerProfile.NotFoundCode)],
        ["PUT /players/me/avatar"] =
        [
            (400, PlatformErrorCodes.Validation), (404, Errors.PlayerProfile.NotFoundCode),
            (409, PlatformErrorCodes.ConcurrencyConflict), (413, PlatformErrorCodes.PayloadTooLarge),
            (415, PlatformErrorCodes.UnsupportedMediaType)
        ],
        ["GET /players/{id}/avatar"] = [(404, Errors.Avatar.NotFoundCode)],
        ["PUT /players/me/nickname"] =
        [
            (404, Errors.PlayerProfile.NotFoundCode), (409, Errors.PlayerProfile.NicknameTakenCode),
            (409, PlatformErrorCodes.ConcurrencyConflict)
        ],
        ["PUT /players/me/display-name"] =
            [(404, Errors.PlayerProfile.NotFoundCode), (409, PlatformErrorCodes.ConcurrencyConflict)],
        ["DELETE /accounts/me"] =
        [
            (404, Errors.PlayerProfile.NotFoundCode), (409, Errors.Roles.OwnerCannotDeactivateCode),
            (409, PlatformErrorCodes.ConcurrencyConflict)
        ],
        ["POST /admin/accounts/{id}/ban"] =
        [
            (403, Errors.Roles.ProtectedCode), (404, Errors.PlayerProfile.NotFoundCode),
            (409, Errors.PlayerProfile.AlreadyBannedCode), (409, PlatformErrorCodes.ConcurrencyConflict)
        ],
        ["POST /admin/accounts/{id}/unban"] =
        [
            (404, Errors.PlayerProfile.NotFoundCode), (409, Errors.PlayerProfile.NotBannedCode),
            (409, PlatformErrorCodes.ConcurrencyConflict)
        ],
        ["POST /admin/accounts/{id}/deactivate"] =
        [
            (403, Errors.Roles.ProtectedCode), (404, Errors.PlayerProfile.NotFoundCode),
            (409, PlatformErrorCodes.ConcurrencyConflict)
        ],
        ["POST /admin/accounts/{id}/reactivate"] =
        [
            (404, Errors.PlayerProfile.NotFoundCode), (409, Errors.PlayerProfile.NotDeactivatedCode),
            (409, PlatformErrorCodes.ConcurrencyConflict)
        ],
        ["POST /admin/accounts/{id}/grant-admin"] =
        [
            (404, Errors.PlayerProfile.NotFoundCode), (409, Errors.Roles.OwnerFixedCode), (409, Errors.Roles.NotEligibleCode),
            (409, PlatformErrorCodes.ConcurrencyConflict)
        ],
        ["POST /admin/accounts/{id}/revoke-admin"] =
        [
            (404, Errors.PlayerProfile.NotFoundCode), (409, Errors.Roles.OwnerFixedCode),
            (409, PlatformErrorCodes.ConcurrencyConflict)
        ],
        ["GET /admin/email-templates"] = TheProvidersAnswers,
        ["GET /admin/email-templates/{id}"] = ATemplatesAnswers,
        ["POST /admin/email-templates"] = TheProvidersAnswers,
        ["PATCH /admin/email-templates/{id}"] = ATemplatesAnswers,
        ["DELETE /admin/email-templates/{id}"] = ATemplatesAnswers,
        ["POST /admin/email-templates/{id}/publish"] = ATemplatesAnswers,
    };

    private JsonElement _document;

    [OneTimeSetUp]
    public async Task ReadTheDocument() => _document = await ApiDocumentChecks.ReadAsync(CreateClient());

    [Test]
    public void TheDocument_ShouldKeepThePlatformsForm() => ApiDocumentChecks.ProblemsOf(_document).ShouldBeNone();

    [Test]
    public void EveryRoute_ShouldDeclareTheRefusalsOfItsDomain() =>
        ApiDocumentChecks.MissingAnswers(_document, DomainRefusals).ShouldBeNone();

    [Test]
    public void TheAvatar_ShouldBeAnsweredAsItsImage()
    {
        var image = _document.GetProperty("paths").GetProperty("/players/{id}/avatar").GetProperty("get")
            .GetProperty("responses").GetProperty("200").GetProperty("content");

        image.EnumerateObject().Select(media => media.Name).Should().Equal(AvatarSizes.ContentType);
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
}
