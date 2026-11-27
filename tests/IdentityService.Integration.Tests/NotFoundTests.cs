using System.Net;
using System.Text.Json;
using NUnit.Framework;
using Platform.Shared.Testing;
using TurnBasedGame.IdentityService.Domain.Errors;

namespace TurnBasedGame.IdentityService.Integration.Tests;

/// <summary>
/// "Not found" is one answer: a profile that is missing, not confirmed yet or deactivated answers the same 404 with the
/// profile's code on reads and commands alike, whatever key it was looked up by; an avatar with nothing to show answers
/// the avatar's code, whatever the reason.
/// </summary>
[TestFixture]
public sealed class NotFoundTests : IdentityIntegrationTestBase
{
    [Test]
    public async Task AProfileNoPlayerSees_ShouldBeOneNotFound()
    {
        TestLog.Arrange("a player and an admin; an account not confirmed yet and an id of no one");
        var client = CreateClient();
        var token = await RegisterConfirmAndGetTokenAsync(client, UniqueEmail("seeker"));
        var adminToken = await RegisterConfirmAndGetTokenAsync(CreateClient(), UniqueEmail("not-found-admin"), admin: true);
        var pending = await PendingProfileAsync();
        var missing = Guid.CreateVersion7();

        TestLog.Act("the player reads both; the admin bans and deactivates the missing one");
        var answers = new[]
        {
            await client.SendAsync(Bearer(HttpMethod.Get, $"/players/{missing}", token)),
            await client.SendAsync(Bearer(HttpMethod.Get, $"/players/{pending}", token)),
            await client.SendAsync(Bearer(HttpMethod.Post, $"/admin/players/{missing}/ban", adminToken, new { reason = "Spam" })),
            await client.SendAsync(Bearer(HttpMethod.Post, $"/players/{missing}/deactivate", adminToken)),
        };

        TestLog.Assert("every answer is the same 404 with the profile's code");
        (await NotAnswering(answers, DomainErrors.PlayerProfile.NotFoundCode)).ShouldBeNone();
    }

    [Test]
    public async Task TheCallersOwnProfileGone_ShouldBeTheSameNotFound()
    {
        TestLog.Arrange("a player who deactivated the account, the access token still alive");
        var client = CreateClient();
        var token = await RegisterConfirmAndGetTokenAsync(client, UniqueEmail("gone"));
        (await client.SendAsync(Bearer(HttpMethod.Delete, "/players/me", token))).EnsureSuccessStatusCode();

        TestLog.Act("read the own profile, deactivate again, rename");
        var answers = new[]
        {
            await client.SendAsync(Bearer(HttpMethod.Get, "/players/me", token)),
            await client.SendAsync(Bearer(HttpMethod.Delete, "/players/me", token)),
            await client.SendAsync(Bearer(HttpMethod.Put, "/players/me/display-name", token, new { displayName = UniqueDisplayName() })),
        };

        TestLog.Assert("every answer is the same 404 with the profile's code");
        (await NotAnswering(answers, DomainErrors.PlayerProfile.NotFoundCode)).ShouldBeNone();
    }

    [Test]
    public async Task AnAvatarWithNothingToShow_ShouldBeOneNotFound()
    {
        TestLog.Arrange("a player without an avatar, an account not confirmed yet, an id of no one");
        var client = CreateClient();
        var token = await RegisterConfirmAndGetTokenAsync(client, UniqueEmail("no-avatar"));
        var withoutAvatar = await GetProfileIdByUserIdAsync(
            await RegisterAndConfirmAsync(CreateClient(), UniqueEmail("plain")));
        var pending = await PendingProfileAsync();

        TestLog.Act("read each one's avatar");
        var answers = new[]
        {
            await client.SendAsync(Bearer(HttpMethod.Get, $"/players/{withoutAvatar}/avatar?size=64", token)),
            await client.SendAsync(Bearer(HttpMethod.Get, $"/players/{pending}/avatar?size=64", token)),
            await client.SendAsync(Bearer(HttpMethod.Get, $"/players/{Guid.CreateVersion7()}/avatar?size=64", token)),
        };

        TestLog.Assert("every answer is the same 404 with the avatar's code");
        (await NotAnswering(answers, DomainErrors.Avatar.NotFoundCode)).ShouldBeNone();
    }

    /// <summary>The profile id of an account registered and not confirmed — one players do not see.</summary>
    private async Task<Guid> PendingProfileAsync()
    {
        var email = UniqueEmail("pending");
        await RegisterAsync(CreateClient(), email);
        return await GetProfileIdByUserIdAsync((await QueuedConfirmationEmailsAsync(email)).Single().UserId);
    }

    /// <summary>Each answer that is not a 404 with the code, named by its request.</summary>
    private static async Task<List<string>> NotAnswering(IEnumerable<HttpResponseMessage> answers, string code)
    {
        var wrong = new List<string>();
        foreach (var answer in answers)
        {
            var body = await answer.Content.ReadAsStringAsync();
            var answered = body.Length > 0 && JsonElement.Parse(body) is { ValueKind: JsonValueKind.Object } json
                && json.TryGetProperty("errorCode", out var errorCode)
                    ? errorCode.GetString()
                    : null;
            if (answer.StatusCode != HttpStatusCode.NotFound || answered != code)
            {
                wrong.Add($"{answer.RequestMessage!.Method} {answer.RequestMessage.RequestUri!.AbsolutePath}: {(int)answer.StatusCode} {answered}");
            }
        }

        return wrong;
    }
}
