using System.Net;
using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;
using Platform.Shared.Testing;

namespace TurnBasedGame.IdentityService.Integration.Tests;

/// <summary>
/// The sign-in here (this service's own cookie), which lets an app's sign-in through without the password: it carries the
/// account's security stamp, checked at every use — a changed password, reset or e-mail address changes the stamp, and
/// every other sign-in ends at once — and lives <c>Auth:SignInLifetime</c> without use.
/// </summary>
[TestFixture]
public sealed class SignInCookieTests : IdentityIntegrationTestBase
{
    /// <summary>The service's clock: a test moves it instead of waiting.</summary>
    private readonly FakeTimeProvider _clock = new(DateTimeOffset.UtcNow);

    protected override void ConfigureTestServices(IServiceCollection services) => services.AddSingleton<TimeProvider>(_clock);

    [Test]
    public async Task ASignIn_AfterTheAccountsSecurityStampChanged_ShouldAskForThePasswordAgain()
    {
        TestLog.Arrange("a player signed in here");
        var (client, email) = await SignedInAsync("stamp");

        TestLog.Act("the account's security stamp changes — as a changed password changes it — and an app asks for a sign-in");
        using (var scope = Factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser<Guid>>>();
            (await users.UpdateSecurityStampAsync((await users.FindByEmailAsync(email))!)).Succeeded.Should().BeTrue();
        }

        var response = await client.GetAsync(AuthorizationRequest(BffClient.User).Path);

        TestLog.Assert("on to the sign-in page, not back to the app");
        SignInPageAsked(response).Should().BeTrue();
    }

    [TestCase(29, false, TestName = "ASignIn_UsedWithinItsLifetime_ShouldLetTheAppInWithoutThePassword")]
    [TestCase(31, true, TestName = "ASignIn_UnusedLongerThanItsLifetime_ShouldAskForThePasswordAgain")]
    public async Task ASignIn_ShouldLiveItsLifetimeWithoutUse(int minutesLater, bool asksForThePassword)
    {
        TestLog.Arrange("a player signed in here");
        var (client, _) = await SignedInAsync("lifetime");

        TestLog.Act($"{minutesLater} minutes later an app asks for a sign-in");
        _clock.Advance(TimeSpan.FromMinutes(minutesLater));
        var response = await client.GetAsync(AuthorizationRequest(BffClient.User).Path);

        TestLog.Assert(asksForThePassword ? "on to the sign-in page" : "back to the app, no password asked");
        SignInPageAsked(response).Should().Be(asksForThePassword);
    }

    [Test]
    public void ASignInLifetimeOfNoLength_ShouldStopTheStart_NamingItsKey()
    {
        using var service = Factory.WithWebHostBuilder(builder => builder.UseSetting("Auth:SignInLifetime", "00:00:00"));

        var start = () => service.Server;

        start.Should().Throw<Exception>().Where(failure => failure.ToString().Contains("Auth:SignInLifetime must be positive"));
    }

    private async Task<(HttpClient Client, string Email)> SignedInAsync(string prefix)
    {
        var client = CreateClient();
        var email = UniqueEmail(prefix);
        await RegisterAndConfirmAsync(client, email);
        (await PostLoginAsync(client, email, Password)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        return (client, email);
    }

    private static bool SignInPageAsked(HttpResponseMessage response)
    {
        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        return response.Headers.Location!.IsAbsoluteUri && response.Headers.Location.AbsolutePath == "/login";
    }
}
