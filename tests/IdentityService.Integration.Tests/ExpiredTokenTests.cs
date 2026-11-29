using System.Net;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using NUnit.Framework;
using Platform.Shared.Testing;

namespace TurnBasedGame.IdentityService.Integration.Tests;

/// <summary>
/// This service's own routes refuse an access token once it has expired — no slack of minutes past it, which would let a
/// banned account's token in beyond its short life (the services' validation allows 30 seconds for drifting clocks; this
/// service validates its own tokens with OpenIddict).
/// </summary>
[TestFixture]
public sealed class ExpiredTokenTests : IdentityIntegrationTestBase
{
    [Test]
    public async Task ATokenPastItsExpiry_ShouldBeRefused()
    {
        TestLog.Arrange("the service issuing tokens that live one second; a player's token");
        using var shortLived = Factory.WithWebHostBuilder(builder => builder.UseSetting("Auth:AccessTokenLifetime", "00:00:01"));
        using var client = shortLived.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = true });
        var token = (await CompleteAuthorizationCodeFlowAsync(client, await RegisteredEmailAsync(client))).access_token;

        TestLog.Act("the player calls once the token has expired");
        await Task.Delay(TimeSpan.FromSeconds(3));
        var response = await client.SendAsync(Bearer(HttpMethod.Get, "/players/me", token));

        TestLog.Assert("refused");
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    private async Task<string> RegisteredEmailAsync(HttpClient client)
    {
        var email = UniqueEmail("expired-token");
        await RegisterAndConfirmAsync(client, email);
        return email;
    }
}
