using System.Net;
using FluentAssertions;
using NUnit.Framework;
using Platform.Shared.Testing;

namespace TurnBasedGame.IdentityService.Integration.Tests;

/// <summary>
/// The end of a sign-in (OpenID Connect RP-Initiated Logout): a BFF's sign-out sends the browser to the end session
/// endpoint, which clears this service's sign-in cookie — so an authorization afterwards asks for the password again — and
/// sends the browser back to the client's own post-logout address, and to no other.
/// </summary>
[TestFixture]
public sealed class EndSessionTests : IdentityIntegrationTestBase
{
    [Test]
    public async Task EndingTheSignIn_ShouldClearItsCookie_AndSendTheBrowserBackToTheClient()
    {
        TestLog.Arrange("a player signed in here (the sign-in cookie)");
        var client = CreateClient();
        var email = UniqueEmail("end-session");
        await RegisterAndConfirmAsync(client, email);
        (await PostLoginAsync(client, email, "Password123")).StatusCode.Should().Be(HttpStatusCode.Redirect);

        TestLog.Act("the player app's BFF sends the browser to end the sign-in");
        var response = await client.GetAsync(EndSession(BffClient.User.PostLogoutRedirectUri, "state-1"));

        TestLog.Assert("back to the client's address with its state; an authorization now leads to the sign-in page");
        response.StatusCode.Should().Be(HttpStatusCode.Redirect, await response.Content.ReadAsStringAsync());
        response.Headers.Location!.AbsoluteUri.Should().StartWith(BffClient.User.PostLogoutRedirectUri).And.Contain("state=state-1");
        var authorize = await client.GetAsync(AuthorizationRequest(BffClient.User).Path);
        authorize.StatusCode.Should().Be(HttpStatusCode.Redirect);
        authorize.Headers.Location!.AbsolutePath.Should().Be("/login");
    }

    [Test]
    public async Task EndingTheSignIn_ShouldSendTheBrowserToNoOtherAddress()
    {
        var response = await CreateClient().GetAsync(EndSession("https://elsewhere.example/signout-callback-oidc", "state-2"));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        response.Headers.Location.Should().BeNull();
    }

    private static string EndSession(string postLogoutRedirectUri, string state) =>
        $"/connect/endsession?client_id={BffClient.User.ClientId}&post_logout_redirect_uri={Uri.EscapeDataString(postLogoutRedirectUri)}&state={state}";
}
