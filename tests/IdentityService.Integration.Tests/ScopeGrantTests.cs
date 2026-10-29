using FluentAssertions;
using NUnit.Framework;
using Platform.Shared.Security;
using TurnBasedGame.IdentityService.Infrastructure.Auth;

namespace TurnBasedGame.IdentityService.Integration.Tests;

/// <summary>The account part of the granted scopes: a scope that needs a role the account lacks.</summary>
[TestFixture]
public sealed class ScopeGrantTests
{
    private static readonly string[] PlayerApp = ["openid", "profile", "offline_access"];
    private static readonly string[] AdminApp = [.. PlayerApp, PlatformAdminRequirement.RequiredScope];

    [Test]
    public void EveryAccount_MayHoldThePlayerAppScopes()
        => ScopeGrant.NotAllowed(PlayerApp, []).Should().BeEmpty();

    [Test]
    public void APlayer_MayNotHoldTheAdminScope()
        => ScopeGrant.NotAllowed(AdminApp, []).Should().Equal(PlatformAdminRequirement.RequiredScope);

    [Test]
    public void AnAdmin_MayHoldTheAdminScope()
        => ScopeGrant.NotAllowed(AdminApp, [AccountRoles.Admin]).Should().BeEmpty();
}
