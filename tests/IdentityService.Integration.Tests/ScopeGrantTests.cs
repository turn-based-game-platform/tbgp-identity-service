using FluentAssertions;
using NUnit.Framework;
using Platform.Shared.Security;
using TurnBasedGame.IdentityService.Infrastructure.Auth;

namespace TurnBasedGame.IdentityService.Integration.Tests;

/// <summary>
/// The account part of the granted scopes: a scope that needs a role the account lacks, or a sign-in it was not made with.
/// </summary>
[TestFixture]
public sealed class ScopeGrantTests
{
    private static readonly string[] PlayerApp = ["openid", "profile", "offline_access"];
    private static readonly string[] AdminApp = [.. PlayerApp, PlatformAdminRequirement.RequiredScope];

    [TestCase(SignInClaims.Password)]
    [TestCase(SignInClaims.Passkey)]
    public void EveryAccount_MayHoldThePlayerAppScopes_HoweverSignedIn(string method)
        => ScopeGrant.NotAllowed(PlayerApp, [], method).Should().BeEmpty();

    [Test]
    public void APlayer_MayNotHoldTheAdminScope_EvenSignedInWithAKey()
        => ScopeGrant.NotAllowed(AdminApp, [], SignInClaims.Passkey).Should().Equal(PlatformAdminRequirement.RequiredScope);

    [TestCase(AccountRoles.Admin)]
    [TestCase(AccountRoles.Owner)]
    public void AnAdmin_MayHoldTheAdminScope_SignedInWithAKey(string role)
        => ScopeGrant.NotAllowed(AdminApp, [role], SignInClaims.Passkey).Should().BeEmpty();

    [TestCase(SignInClaims.Password)]
    [TestCase(null)]
    public void AnAdmin_MayNotHoldTheAdminScope_SignedInOtherwise(string? method)
        => ScopeGrant.NotAllowed(AdminApp, [AccountRoles.Admin], method).Should().Equal(PlatformAdminRequirement.RequiredScope);
}
