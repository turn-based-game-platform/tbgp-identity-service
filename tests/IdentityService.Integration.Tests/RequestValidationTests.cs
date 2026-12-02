using System.Net;
using System.Text.Json;
using FluentAssertions;
using NUnit.Framework;
using Platform.Shared.Testing;
using TurnBasedGame.IdentityService.Domain.Entities;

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
    public async Task UpdateNickname_ShouldNameTheField()
    {
        var client = CreateClient();
        var token = await RegisterConfirmAndGetTokenAsync(client, UniqueEmail("rename-field"));

        var response = await client.SendAsync(Bearer(HttpMethod.Put, "/players/me/nickname", token, new { nickname = "" }));

        var errors = await ErrorsAsync(response);
        errors.Should().ContainKey("nickname").WhoseValue.GetProperty("message").GetString().Should().Be("Nickname is required.");
    }

    [TestCase("Аlice", TestName = "UpdateNickname_WithACyrillicLetter_ShouldBeRefusedUnderTheField")] // its first letter Cyrillic, on purpose — gitleaks:allow
    [TestCase("Ali ce", TestName = "UpdateNickname_WithASpace_ShouldBeRefusedUnderTheField")]
    [TestCase("Alice🙂", TestName = "UpdateNickname_WithAnEmoji_ShouldBeRefusedUnderTheField")]
    public async Task UpdateNickname_OutsideTheRule_ShouldBeRefusedUnderTheField(string nickname)
    {
        // Latin letters, digits, '_', '-' and '.' only: a mixed alphabet passes for another player's nickname.
        var client = CreateClient();
        var token = await RegisterConfirmAndGetTokenAsync(client, UniqueEmail("rename-rule"));

        var response = await client.SendAsync(Bearer(HttpMethod.Put, "/players/me/nickname", token, new { nickname }));

        var errors = await ErrorsAsync(response);
        errors.Should().ContainKey("nickname").WhoseValue.GetProperty("code").GetString().Should().Be("PlayerProfile.NicknameInvalid");
    }

    [Test]
    public async Task UpdateNickname_ShorterThanASearch_ShouldBeRefusedUnderTheField()
    {
        // A search starts at three characters: a shorter nickname could not be found by it.
        var client = CreateClient();
        var token = await RegisterConfirmAndGetTokenAsync(client, UniqueEmail("rename-short"));

        var response = await client.SendAsync(Bearer(HttpMethod.Put, "/players/me/nickname", token, new { nickname = "ab" }));

        var errors = await ErrorsAsync(response);
        errors.Should().ContainKey("nickname").WhoseValue.GetProperty("code").GetString().Should().Be("Validation.MinimumLength");
    }

    [TestCase("admin")]
    [TestCase("System")]
    [TestCase("OWNER")]
    public async Task UpdateNickname_KeptForThePlatform_ShouldBeRefusedUnderTheField_WhateverItsCase(string nickname)
    {
        // A player named so would pass for the platform's own; the badge tells a real admin, the name must not pretend.
        var client = CreateClient();
        var token = await RegisterConfirmAndGetTokenAsync(client, UniqueEmail("rename-kept"));

        var response = await client.SendAsync(Bearer(HttpMethod.Put, "/players/me/nickname", token, new { nickname }));

        var errors = await ErrorsAsync(response);
        errors.Should().ContainKey("nickname").WhoseValue.GetProperty("code").GetString().Should().Be("PlayerProfile.NicknameReserved");
    }

    [Test]
    public async Task UpdateNickname_AtItsLongest_ShouldBeKept_AndOneLongerRefusedUnderTheField()
    {
        var client = CreateClient();
        var token = await RegisterConfirmAndGetTokenAsync(client, UniqueEmail("rename-longest"));
        var longest = $"n{Guid.NewGuid():N}".PadRight(Nicknames.MaxLength, 'x');

        var tooLong = await client.SendAsync(Bearer(HttpMethod.Put, "/players/me/nickname", token, new { nickname = longest + "x" }));
        var kept = await client.SendAsync(Bearer(HttpMethod.Put, "/players/me/nickname", token, new { nickname = longest }));

        (await ErrorsAsync(tooLong)).Should().ContainKey("nickname")
            .WhoseValue.GetProperty("code").GetString().Should().Be("Validation.MaximumLength");
        kept.StatusCode.Should().Be(HttpStatusCode.NoContent, await kept.Content.ReadAsStringAsync());
    }

    [Test]
    public async Task Ban_WithTheLongestReason_ShouldBeDone_AndOneLongerRefusedUnderTheField()
    {
        var client = CreateClient();
        var token = await RegisterConfirmAndGetTokenAsync(client, UniqueEmail("ban-longest"), admin: true);
        var playerId = await RegisterAndConfirmAsync(CreateClient(), UniqueEmail("ban-longest-player"));
        var longest = new string('r', PlayerProfile.MaxBanReasonLength);

        var tooLong = await client.SendAsync(Bearer(HttpMethod.Post, $"/admin/accounts/{playerId}/ban", token, new { reason = longest + "r" }));
        var done = await client.SendAsync(Bearer(HttpMethod.Post, $"/admin/accounts/{playerId}/ban", token, new { reason = longest }));

        (await ErrorsAsync(tooLong)).Should().ContainKey("reason")
            .WhoseValue.GetProperty("code").GetString().Should().Be("Validation.MaximumLength");
        done.StatusCode.Should().Be(HttpStatusCode.NoContent, await done.Content.ReadAsStringAsync());
    }

    [Test]
    public async Task Ban_ShouldNameTheReasonField()
    {
        var client = CreateClient();
        var token = await RegisterConfirmAndGetTokenAsync(client, UniqueEmail("ban-field"), admin: true);

        var response = await client.SendAsync(Bearer(HttpMethod.Post, $"/admin/accounts/{Guid.NewGuid()}/ban", token, new { reason = "" }));

        var errors = await ErrorsAsync(response);
        errors.Should().ContainKey("reason").WhoseValue.GetProperty("code").GetString().Should().Be("Validation.NotEmpty");
    }

    /// <summary>The 400 validation problem's errors, keyed by field.</summary>
    private static async Task<Dictionary<string, JsonElement>> ErrorsAsync(HttpResponseMessage response) =>
        (await response.ShouldBeProblemAsync(HttpStatusCode.BadRequest, "General.Validation"))
            .GetProperty("errors").EnumerateArray().ToDictionary(e => e.GetProperty("field").GetString()!);
}
