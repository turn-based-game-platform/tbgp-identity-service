using System.Net;
using FluentAssertions;
using NUnit.Framework;
using Platform.Shared.Testing;

namespace TurnBasedGame.IdentityService.Integration.Tests;

/// <summary>
/// <c>POST /logout</c> ends the login session and sends the browser back to the login page. The redirect
/// used to be lost: the handler was bound as a <c>RequestDelegate</c>, which discards a returned result.
/// </summary>
[TestFixture]
public sealed class LogoutTests : IdentityIntegrationTestBase
{
    [Test]
    public async Task Logout_ShouldRedirectToTheLoginPage()
    {
        TestLog.Arrange("a confirmed player signed in with the login cookie");
        var client = CreateClient();
        var email = UniqueEmail("logout");
        await RegisterAndConfirmAsync(client, email);
        (await PostLoginAsync(client, email, "Password123")).StatusCode.Should().Be(HttpStatusCode.Redirect);

        TestLog.Act("log out");
        var response = await client.PostAsync("/logout", null);

        TestLog.Assert("a redirect to /login");
        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        response.Headers.Location!.OriginalString.Should().Be("/login");
    }
}
