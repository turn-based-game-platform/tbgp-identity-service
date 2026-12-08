using FluentAssertions;
using NUnit.Framework;
using Platform.Shared.Security;
using Platform.Shared.Testing;
using TurnBasedGame.IdentityService.Infrastructure.Auth;

namespace TurnBasedGame.IdentityService.Integration.Tests;

/// <summary>
/// Who may call each route, read from the routes themselves: anyone only the account pages a visitor needs before
/// signing in, the process's probes and — where the deployment publishes it, as the tests' host does — the API document;
/// the pages of one's own account only the person signed in here; an admin route
/// only an admin, or the owner on the owner's own — managing the admins and the email templates; closing one's own
/// account any signed-in caller — so a new route cannot open, or a route lose its policy, without this test failing.
/// </summary>
[TestFixture]
public sealed class RouteAccessTests : IdentityIntegrationTestBase
{
    [Test]
    public void TheRoutesAnyoneMayCall_ShouldBeTheAccountPagesTheProbesAndTheApiDocument()
    {
        var open = RouteAccess.Of(Factory.Services).Where(route => route.Anonymous).Select(route => route.Route);

        open.Should().BeEquivalentTo(
            "GET /login", "POST /login", "POST /login/passkey", "POST /login/passkey/request-options",
            "GET /register", "POST /register", "GET /register/sent", "POST /resend-confirmation", "GET /confirm-email",
            "GET /forgot-password", "POST /forgot-password", "GET /forgot-password/sent", "GET /reset-password", "POST /reset-password",
            "GET /restore-email", "POST /restore-email",
            "GET /health", "GET /ready", "GET /version",
            "GET /openapi/{documentName}.json",
            "GET /scalar/{documentName?}", "GET /scalar/scalar.js", "GET /scalar/scalar.aspnetcore.js", "GET /scalar/favicon.svg");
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

    [Test]
    public void TheOwnersRoutes_ShouldBeManagingTheAdmins_AndTheEmailTemplates()
    {
        // A template is what the platform sends in its own name: an admin who could change one could stop the
        // registrations or send any text from the platform's address.
        var owners = RouteAccess.Of(Factory.Services)
            .Where(route => route.Policies.Contains(IdentityPolicies.Owner))
            .Select(route => route.Route);

        owners.Should().BeEquivalentTo(
            "POST /admin/accounts/{id:guid}/grant-admin", "POST /admin/accounts/{id:guid}/revoke-admin",
            "GET /admin/email-templates/", "POST /admin/email-templates/", "GET /admin/email-templates/{id}",
            "PATCH /admin/email-templates/{id}", "DELETE /admin/email-templates/{id}", "POST /admin/email-templates/{id}/publish");
    }

    [Test]
    public void TheAccountsOwnPages_ShouldTakeTheSignInHere()
    {
        // A page that changes how an account signs in is opened by the person signed in here, never by an app's token.
        var pages = RouteAccess.Of(Factory.Services).Where(route => route.Route.Contains(" /account/", StringComparison.Ordinal)).ToList();

        pages.Select(route => route.Route).Should().BeEquivalentTo(
            "GET /account/password", "POST /account/password",
            "GET /account/email", "POST /account/email", "GET /account/email/confirm", "POST /account/email/confirm",
            "GET /account/security", "POST /account/security/passkeys/ask-to-add", "POST /account/security/passkeys/ask-to-remove",
            "GET /account/security/passkeys/add", "POST /account/security/passkeys/add", "POST /account/security/passkeys/creation-options",
            "GET /account/security/passkeys/remove", "POST /account/security/passkeys/remove");
        pages.Where(route => route.Anonymous || !route.Policies.Contains(IdentityPolicies.SignedInHere))
            .Select(route => route.Route)
            .ShouldBeNone();
    }

    [Test]
    public void TheAccountRoutes_ShouldBeTheAdmins_AndClosingOnesOwnAccountASignedInCallers()
    {
        var routes = RouteAccess.Of(Factory.Services);

        routes.Where(route => route.Route.Contains(" /admin/accounts", StringComparison.Ordinal)
                && !route.Policies.Contains(IdentityPolicies.Owner)
                && !route.Policies.Contains(PlatformPolicies.Admin))
            .Select(route => route.Route)
            .ShouldBeNone();
        var closing = routes.Should().ContainSingle(route => route.Route == "DELETE /accounts/me").Subject;
        closing.Anonymous.Should().BeFalse("only a signed-in caller closes an account — their own");
        closing.Policies.Should().BeEmpty("any signed-in caller may close their own account");
    }
}
