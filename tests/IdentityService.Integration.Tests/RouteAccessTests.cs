using FluentAssertions;
using NUnit.Framework;
using Platform.Shared.Security;
using Platform.Shared.Testing;
using TurnBasedGame.IdentityService.Infrastructure.Auth;

namespace TurnBasedGame.IdentityService.Integration.Tests;

/// <summary>
/// Who may call each route, read from the routes themselves: anyone only the account pages a visitor needs before
/// signing in and the process's probes; an admin route only an admin, or the owner on the owner's own — so a new route
/// cannot open, or an admin route lose its policy, without this test failing.
/// </summary>
[TestFixture]
public sealed class RouteAccessTests : IdentityIntegrationTestBase
{
    [Test]
    public void TheRoutesAnyoneMayCall_ShouldBeTheAccountPagesAndTheProbes()
    {
        var open = RouteAccess.Of(Factory.Services).Where(route => route.Anonymous).Select(route => route.Route);

        open.Should().BeEquivalentTo(
            "GET /login", "POST /login", "POST /logout",
            "GET /register", "POST /register", "GET /register/sent", "POST /resend-confirmation", "GET /confirm-email",
            "GET /health", "GET /ready", "GET /version");
    }

    [Test]
    public void EveryAdminRoute_ShouldRequireTheAdminPolicy_OrTheOwners()
    {
        var admin = RouteAccess.Of(Factory.Services).Where(route => route.Route.Contains(" /admin/", StringComparison.Ordinal)).ToList();

        admin.Should().NotBeEmpty();
        admin.Where(route => route.Anonymous
                || !(route.Policies.Contains(PlatformPolicies.Admin) || route.Policies.Contains(IdentityPolicies.Owner)))
            .Select(route => route.Route)
            .ShouldBeNone();
    }
}
