using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using NUnit.Framework;

namespace TurnBasedGame.IdentityService.Integration.Tests;

/// <summary>
/// Each identity validator reports its failures under the request's own field names (camelCase, as the
/// client sent them) with a stable code, so the frontend can bind every error to its input. The shape itself
/// is proven in the libs; here — that this service's validators name the right fields.
/// </summary>
[TestFixture]
public sealed class RequestValidationTests : IdentityIntegrationTestBase
{
    [Test]
    public async Task UpdateDisplayName_ShouldNameTheField()
    {
        var client = CreateClient();
        var token = await RegisterConfirmAndGetTokenAsync(client, UniqueEmail("rename-field"));

        var response = await client.SendAsync(Bearer(HttpMethod.Put, "/players/me/display-name", token, new { displayName = "" }));

        var errors = await ErrorsAsync(response);
        errors.Should().ContainKey("displayName").WhoseValue.GetProperty("message").GetString().Should().Be("Display name is required.");
    }

    [TestCase("Аlice", TestName = "UpdateDisplayName_WithACyrillicLetter_ShouldBeRefusedUnderTheField")] // its first letter Cyrillic, on purpose — gitleaks:allow
    [TestCase("Ali ce", TestName = "UpdateDisplayName_WithASpace_ShouldBeRefusedUnderTheField")]
    [TestCase("Alice🙂", TestName = "UpdateDisplayName_WithAnEmoji_ShouldBeRefusedUnderTheField")]
    public async Task UpdateDisplayName_OutsideTheRule_ShouldBeRefusedUnderTheField(string displayName)
    {
        // Latin letters, digits, '_', '-' and '.' only: a mixed alphabet passes for another player's name.
        var client = CreateClient();
        var token = await RegisterConfirmAndGetTokenAsync(client, UniqueEmail("rename-rule"));

        var response = await client.SendAsync(Bearer(HttpMethod.Put, "/players/me/display-name", token, new { displayName }));

        var errors = await ErrorsAsync(response);
        errors.Should().ContainKey("displayName").WhoseValue.GetProperty("code").GetString().Should().Be("PlayerProfile.DisplayNameInvalid");
    }

    [Test]
    public async Task UpdateDisplayName_ShorterThanASearch_ShouldBeRefusedUnderTheField()
    {
        // A search starts at three characters: a shorter name could not be found by it.
        var client = CreateClient();
        var token = await RegisterConfirmAndGetTokenAsync(client, UniqueEmail("rename-short"));

        var response = await client.SendAsync(Bearer(HttpMethod.Put, "/players/me/display-name", token, new { displayName = "ab" }));

        var errors = await ErrorsAsync(response);
        errors.Should().ContainKey("displayName").WhoseValue.GetProperty("code").GetString().Should().Be("Validation.MinimumLength");
    }

    [Test]
    public async Task Ban_ShouldNameTheReasonField()
    {
        var client = CreateClient();
        var token = await RegisterConfirmAndGetTokenAsync(client, UniqueEmail("ban-field"), admin: true);

        var response = await client.SendAsync(Bearer(HttpMethod.Post, $"/admin/players/{Guid.NewGuid()}/ban", token, new { reason = "" }));

        var errors = await ErrorsAsync(response);
        errors.Should().ContainKey("reason").WhoseValue.GetProperty("code").GetString().Should().Be("Validation.NotEmpty");
    }

    /// <summary>The 400 validation problem's errors, keyed by field.</summary>
    private static async Task<Dictionary<string, JsonElement>> ErrorsAsync(HttpResponseMessage response)
    {
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("errorCode").GetString().Should().Be("General.Validation");
        return body.GetProperty("errors").EnumerateArray().ToDictionary(e => e.GetProperty("field").GetString()!);
    }
}
