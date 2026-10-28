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
    public async Task Register_ShouldNameEachInvalidField()
    {
        var client = CreateClient();

        var response = await client.PostAsJsonAsync("/register", new { email = "not-an-email", password = "short", displayName = "" });

        var errors = await ErrorsAsync(response);
        errors.Should().ContainKey("email").WhoseValue.GetProperty("code").GetString().Should().Be("Validation.Email");
        errors.Should().ContainKey("password").WhoseValue.GetProperty("code").GetString().Should().Be("Validation.MinimumLength");
        errors["password"].GetProperty("params").GetProperty("minLength").GetInt32().Should().Be(8);
        errors.Should().ContainKey("displayName").WhoseValue.GetProperty("code").GetString().Should().Be("Validation.NotEmpty");
    }

    [Test]
    public async Task ConfirmEmail_ShouldNameEachInvalidField()
    {
        var client = CreateClient();

        var response = await client.PostAsJsonAsync("/confirm-email", new { userId = Guid.Empty, token = "" });

        var errors = await ErrorsAsync(response);
        errors.Keys.Should().BeEquivalentTo(["userId", "token"]);
    }

    [Test]
    public async Task UpdateDisplayName_ShouldNameTheField()
    {
        var client = CreateClient();
        var token = await RegisterConfirmAndGetTokenAsync(client, UniqueEmail("rename-field"));

        var response = await client.SendAsync(Bearer(HttpMethod.Put, "/players/me/display-name", token, new { displayName = "" }));

        var errors = await ErrorsAsync(response);
        errors.Should().ContainKey("displayName").WhoseValue.GetProperty("message").GetString().Should().Be("Display name is required.");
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
