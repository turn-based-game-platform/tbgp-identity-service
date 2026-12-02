using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using NUnit.Framework;
using Platform.Shared.Testing;

namespace TurnBasedGame.IdentityService.Integration.Tests;

/// <summary>
/// A player's display name (<c>PUT /players/me/display-name</c>) — their own name beside the nickname, optional: shown
/// to every player as it is kept — composed into one Unicode form and trimmed; a blank one clears it; at most 64
/// characters; never a control character or a mark that turns the direction of the text (a name could otherwise show as
/// another).
/// </summary>
[TestFixture]
public sealed class DisplayNameTests : IdentityIntegrationTestBase
{
    [Test]
    public async Task DisplayName_ShouldBeShownOnTheProfile_ToThePlayerAndToOthers()
    {
        TestLog.Arrange("a player, and another player");
        var client = CreateClient();
        var email = UniqueEmail("display");
        var playerId = await RegisterAndConfirmAsync(client, email);
        var token = (await CompleteAuthorizationCodeFlowAsync(client, email)).access_token;
        var viewer = CreateClient();
        var viewerToken = await RegisterConfirmAndGetTokenAsync(viewer, UniqueEmail("display-viewer"));

        TestLog.Act("the player gives themselves a display name");
        (await SetAsync(client, token, "Jane Doe")).StatusCode.Should().Be(HttpStatusCode.NoContent);

        TestLog.Assert("their own profile and the one the other player reads show it");
        (await DisplayNameAsync(client, token, "/players/me")).Should().Be("Jane Doe");
        (await DisplayNameAsync(viewer, viewerToken, $"/players/{playerId}")).Should().Be("Jane Doe");
    }

    [Test]
    public async Task DisplayName_ShouldBeKeptComposed_AndTrimmed()
    {
        // One name typed two ways is one name: an "e" followed by a combining acute accent is kept as the one composed
        // letter. Both are written by their code points — a combining mark in the source would not show.
        var decomposed = "Rene" + (char)0x0301 + " Dupont";
        var composed = "Ren" + (char)0x00E9 + " Dupont";
        var client = CreateClient();
        var token = await RegisterConfirmAndGetTokenAsync(client, UniqueEmail("display-nfc"));

        (await SetAsync(client, token, $"  {decomposed}  ")).StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await DisplayNameAsync(client, token, "/players/me")).Should().Be(composed);
    }

    [Test]
    public async Task DisplayName_Blank_ShouldClearIt()
    {
        var client = CreateClient();
        var token = await RegisterConfirmAndGetTokenAsync(client, UniqueEmail("display-clear"));

        foreach (var blank in new[] { "", "   ", null })
        {
            TestLog.Arrange("the player has a display name");
            (await SetAsync(client, token, "Jane Doe")).StatusCode.Should().Be(HttpStatusCode.NoContent);

            TestLog.Act($"the player sends {(blank is null ? "none" : $"\"{blank}\"")}");
            (await SetAsync(client, token, blank)).StatusCode.Should().Be(HttpStatusCode.NoContent);

            TestLog.Assert("the display name is gone");
            (await DisplayNameAsync(client, token, "/players/me")).Should().BeNull();
        }
    }

    [Test]
    public async Task DisplayName_ShouldBeAtMostSixtyFourCharacters_AsItIsKept()
    {
        var client = CreateClient();
        var token = await RegisterConfirmAndGetTokenAsync(client, UniqueEmail("display-length"));
        var longest = new string('x', 64);

        TestLog.Act("64 characters; 64 between spaces that are trimmed; 65");
        var accepted = await SetAsync(client, token, longest);
        var acceptedTrimmed = await SetAsync(client, token, $"  {longest}  ");
        var tooLong = await SetAsync(client, token, longest + "x");

        TestLog.Assert("the first two kept, the last refused under the field");
        accepted.StatusCode.Should().Be(HttpStatusCode.NoContent);
        acceptedTrimmed.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await DisplayNameAsync(client, token, "/players/me")).Should().Be(longest);
        (await ErrorsAsync(tooLong)).Should().ContainKey("displayName")
            .WhoseValue.GetProperty("code").GetString().Should().Be("Validation.MaximumLength");
    }

    // The characters are given by their code points: an invisible one in the source would hide what is tested.
    [TestCase(0x0007, TestName = "DisplayName_WithAControlCharacter_ShouldBeRefusedUnderTheField")]
    [TestCase(0x000A, TestName = "DisplayName_WithALineBreak_ShouldBeRefusedUnderTheField")]
    [TestCase(0x202E, TestName = "DisplayName_WithARightToLeftOverride_ShouldBeRefusedUnderTheField")]
    [TestCase(0x200F, TestName = "DisplayName_WithARightToLeftMark_ShouldBeRefusedUnderTheField")]
    [TestCase(0x2066, TestName = "DisplayName_WithADirectionIsolate_ShouldBeRefusedUnderTheField")]
    public async Task DisplayName_WithACharacterThatIsNotText_ShouldBeRefusedUnderTheField(int codePoint)
    {
        var client = CreateClient();
        var token = await RegisterConfirmAndGetTokenAsync(client, UniqueEmail("display-invalid"));

        var response = await SetAsync(client, token, $"Jane{(char)codePoint}Doe");

        (await ErrorsAsync(response)).Should().ContainKey("displayName")
            .WhoseValue.GetProperty("code").GetString().Should().Be("PlayerProfile.DisplayNameInvalid");
        (await DisplayNameAsync(client, token, "/players/me")).Should().BeNull("nothing of a refused name is kept");
    }

    private static Task<HttpResponseMessage> SetAsync(HttpClient client, string token, string? displayName) =>
        client.SendAsync(Bearer(HttpMethod.Put, "/players/me/display-name", token, new { displayName }));

    /// <summary>The display name of the profile at <paramref name="path"/>, as the caller reads it.</summary>
    private static async Task<string?> DisplayNameAsync(HttpClient client, string token, string path)
    {
        var response = await client.SendAsync(Bearer(HttpMethod.Get, path, token));
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var profile = await response.Content.ReadFromJsonAsync<JsonElement>();
        return profile.TryGetProperty("displayName", out var name) && name.ValueKind != JsonValueKind.Null ? name.GetString() : null;
    }

    /// <summary>The 400 validation problem's errors, keyed by field.</summary>
    private static async Task<Dictionary<string, JsonElement>> ErrorsAsync(HttpResponseMessage response) =>
        (await response.ShouldBeProblemAsync(HttpStatusCode.BadRequest, "General.Validation"))
            .GetProperty("errors").EnumerateArray().ToDictionary(e => e.GetProperty("field").GetString()!);
}
