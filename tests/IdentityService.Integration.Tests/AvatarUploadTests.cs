using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using NUnit.Framework;

namespace TurnBasedGame.IdentityService.Integration.Tests;

/// <summary>
/// Every problem with an uploaded avatar is the platform validation error under the form field the client
/// sent (<c>file</c>) — a missing part as well as a wrong type — and a request that is not a form is a 415,
/// not a 500. None of these reach the object store.
/// </summary>
[TestFixture]
public sealed class AvatarUploadTests : IdentityIntegrationTestBase
{
    [Test]
    public async Task MissingFile_ShouldBeAValidationErrorOnTheFileField()
    {
        var (client, token) = await SignedInPlayerAsync();
        var form = new MultipartFormDataContent { { new StringContent("x"), "other" } };

        var response = await UploadAsync(client, token, form);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var error = await SingleErrorAsync(response);
        error.GetProperty("field").GetString().Should().Be("file");
        error.GetProperty("code").GetString().Should().Be("Validation.NotEmpty");
    }

    [Test]
    public async Task WrongFileType_ShouldBeAValidationErrorOnTheFileField()
    {
        var (client, token) = await SignedInPlayerAsync();
        var file = new ByteArrayContent("not an image"u8.ToArray()) { Headers = { ContentType = new MediaTypeHeaderValue("text/plain") } };
        var form = new MultipartFormDataContent { { file, "file", "avatar.txt" } };

        var response = await UploadAsync(client, token, form);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var error = await SingleErrorAsync(response);
        error.GetProperty("field").GetString().Should().Be("file", "the type rule is reported under the field the client sent, not ContentType");
        error.GetProperty("message").GetString().Should().Be("Avatar must be JPEG or PNG.");
    }

    [Test]
    public async Task NotAForm_ShouldBe415()
    {
        var (client, token) = await SignedInPlayerAsync();

        var response = await UploadAsync(client, token, JsonContent.Create(new { file = "x" }));

        response.StatusCode.Should().Be(HttpStatusCode.UnsupportedMediaType);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("errorCode").GetString().Should().Be("General.UnsupportedMediaType");
    }

    private async Task<(HttpClient Client, string Token)> SignedInPlayerAsync()
    {
        var client = CreateClient();
        return (client, await RegisterConfirmAndGetTokenAsync(client, UniqueEmail("avatar")));
    }

    private static Task<HttpResponseMessage> UploadAsync(HttpClient client, string token, HttpContent content)
    {
        var request = Bearer(HttpMethod.Put, "/players/me/avatar", token);
        request.Content = content;
        return client.SendAsync(request);
    }

    private static async Task<JsonElement> SingleErrorAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("errorCode").GetString().Should().Be("General.Validation");
        return body.GetProperty("errors").EnumerateArray().Single();
    }
}
