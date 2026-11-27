using System.Net;
using NUnit.Framework;
using Platform.Shared.Testing;
using TurnBasedGame.IdentityService.Domain.Errors;

namespace TurnBasedGame.IdentityService.Integration.Tests;

/// <summary>
/// "Not found" is one answer: a profile that is missing, not confirmed yet or deactivated answers the same 404 with the
/// profile's code on reads and commands alike, the player's routes and the account's; an avatar with nothing to show
/// answers the avatar's code, whatever the reason.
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
            await client.SendAsync(Bearer(HttpMethod.Post, $"/admin/accounts/{missing}/ban", adminToken, new { reason = "Spam" })),
            await client.SendAsync(Bearer(HttpMethod.Post, $"/admin/accounts/{missing}/deactivate", adminToken)),
        };

        TestLog.Assert("every answer is the same 404 with the profile's code");
        await answers.ShouldAllBeProblemsAsync(HttpStatusCode.NotFound, DomainErrors.PlayerProfile.NotFoundCode);
    }

    [Test]
    public async Task TheCallersOwnProfileGone_ShouldBeTheSameNotFound()
    {
        TestLog.Arrange("a player who deactivated the account, the access token still alive");
        var client = CreateClient();
        var token = await RegisterConfirmAndGetTokenAsync(client, UniqueEmail("gone"));
        (await client.SendAsync(Bearer(HttpMethod.Delete, "/accounts/me", token))).EnsureSuccessStatusCode();

        TestLog.Act("read the own profile, deactivate again, change the nickname and the display name");
        var answers = new[]
        {
            await client.SendAsync(Bearer(HttpMethod.Get, "/players/me", token)),
            await client.SendAsync(Bearer(HttpMethod.Delete, "/accounts/me", token)),
            await client.SendAsync(Bearer(HttpMethod.Put, "/players/me/nickname", token, new { nickname = UniqueNickname() })),
            await client.SendAsync(Bearer(HttpMethod.Put, "/players/me/display-name", token, new { displayName = "Jane Doe" })),
        };

        TestLog.Assert("every answer is the same 404 with the profile's code");
        await answers.ShouldAllBeProblemsAsync(HttpStatusCode.NotFound, DomainErrors.PlayerProfile.NotFoundCode);
    }

    [Test]
    public async Task AnAvatarWithNothingToShow_ShouldBeOneNotFound()
    {
        TestLog.Arrange("a player without an avatar, an account not confirmed yet, an id of no one");
        var client = CreateClient();
        var token = await RegisterConfirmAndGetTokenAsync(client, UniqueEmail("no-avatar"));
        var withoutAvatar = await RegisterAndConfirmAsync(CreateClient(), UniqueEmail("plain"));
        var pending = await PendingProfileAsync();

        TestLog.Act("read each one's avatar");
        var answers = new[]
        {
            await client.SendAsync(Bearer(HttpMethod.Get, $"/players/{withoutAvatar}/avatar?size=64", token)),
            await client.SendAsync(Bearer(HttpMethod.Get, $"/players/{pending}/avatar?size=64", token)),
            await client.SendAsync(Bearer(HttpMethod.Get, $"/players/{Guid.CreateVersion7()}/avatar?size=64", token)),
        };

        TestLog.Assert("every answer is the same 404 with the avatar's code");
        await answers.ShouldAllBeProblemsAsync(HttpStatusCode.NotFound, DomainErrors.Avatar.NotFoundCode);
    }

    /// <summary>The id of an account registered and not confirmed — one players do not see.</summary>
    private async Task<Guid> PendingProfileAsync()
    {
        var email = UniqueEmail("pending");
        await RegisterAsync(CreateClient(), email);
        return (await QueuedConfirmationEmailsAsync(email)).Single().UserId;
    }
}
