using FluentAssertions;
using NUnit.Framework;
using TurnBasedGame.IdentityService.Domain.Entities;

namespace TurnBasedGame.IdentityService.Domain.Tests.Entities;

/// <summary>An address shown where someone other than its owner could read it keeps its first character and its domain.</summary>
[TestFixture]
public sealed class EmailAddressesTests
{
    [TestCase("newcomer@example.com", "n•••@example.com", TestName = "Masked_ShouldKeepTheFirstCharacterAndTheDomain")]
    [TestCase("n@example.com", "•••@example.com", TestName = "Masked_ShouldHideANameOfOneCharacterWhole")]
    [TestCase("a.b@c@example.com", "a•••@example.com", TestName = "Masked_ShouldKeepOnlyTheDomainAfterTheLastAt")]
    [TestCase("🙂smile@example.com", "🙂•••@example.com", TestName = "Masked_ShouldKeepAWholeFirstCharacter_NotHalfOfIt")]
    [TestCase("no-at-all", "•••", TestName = "Masked_ShouldHideWhatIsNoAddressWhole")]
    public void Masked_ShouldHideTheName(string email, string masked) =>
        EmailAddresses.Masked(email).Should().Be(masked);
}
