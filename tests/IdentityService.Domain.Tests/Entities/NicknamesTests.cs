using FluentAssertions;
using NUnit.Framework;
using TurnBasedGame.IdentityService.Domain.Entities;

namespace TurnBasedGame.IdentityService.Domain.Tests.Entities;

/// <summary>The nicknames kept for the platform: each whatever its case, and only the nickname itself.</summary>
[TestFixture]
public sealed class NicknamesTests
{
    [TestCase("admin")]
    [TestCase("Administrator")]
    [TestCase("MODERATOR")]
    [TestCase("sUpPoRt")]
    [TestCase("system")]
    [TestCase("Owner")]
    [TestCase("root")]
    [TestCase("staff")]
    [TestCase("official")]
    public void AName_KeptForThePlatform_ShouldBeReserved_WhateverItsCase(string nickname) =>
        Nicknames.IsReserved(nickname).Should().BeTrue();

    [TestCase("admin1")]
    [TestCase("the-admin")]
    [TestCase("systems")]
    [TestCase("platform-owner")]
    public void ANameThatOnlyHoldsOne_ShouldNotBeReserved(string nickname) =>
        Nicknames.IsReserved(nickname).Should().BeFalse();
}
