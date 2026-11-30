using FluentAssertions;
using NUnit.Framework;
using TurnBasedGame.IdentityService.Domain.Entities;

namespace TurnBasedGame.IdentityService.Domain.Tests.Entities;

/// <summary>
/// The password rule beyond its length: what a guesser tries first is refused — a password made mostly of runs (one
/// character repeated, a sequence, a stretch of a keyboard row, either way, whatever the case) or one holding the
/// account's own name — while a phrase passes, digits and keyboard runs inside it included.
/// </summary>
[TestFixture]
public sealed class PasswordsTests
{
    [TestCase("aaaaaaaaaaaaaaaa", TestName = "OneCharacterRepeated_ShouldBeObvious")]
    [TestCase("1234567890123456", TestName = "ADigitSequence_ShouldBeObvious")]
    [TestCase("9876543210987654", TestName = "ADigitSequenceBackwards_ShouldBeObvious")]
    [TestCase("abcdefghijklmnop", TestName = "ALetterSequence_ShouldBeObvious")]
    [TestCase("QWERTYUIOPasdfgh", TestName = "KeyboardRowsWhateverTheCase_ShouldBeObvious")]
    [TestCase("qwerty-qwerty-qwerty", TestName = "ARowRepeatedWithSeparators_ShouldBeObvious")]
    [TestCase("poiuytrewqlkjhgf", TestName = "KeyboardRowsBackwards_ShouldBeObvious")]
    [TestCase("!@#$%^&*()qwerty", TestName = "TheShiftedDigitRow_ShouldBeObvious")]
    [TestCase("йцукенгшщзхъфыва", TestName = "ACyrillicKeyboardRow_ShouldBeObvious")] // gitleaks:allow
    [TestCase("dragon1234567890", TestName = "AShortWordBesideASequence_ShouldBeObvious")]
    public void ARunsPassword_ShouldBeObvious(string password) => Passwords.IsObvious(password).Should().BeTrue();

    [TestCase("correct horse battery staple", TestName = "APhrase_ShouldNotBeObvious")]
    [TestCase("my cat is 12345678 years old", TestName = "APhraseWithASequenceInside_ShouldNotBeObvious")]
    [TestCase("password12345678", TestName = "EightCharactersBesideTheRuns_ShouldNotBeObvious")]
    [TestCase("Zebra-Kettle-42-Orbit", TestName = "WordsDigitsAndSeparators_ShouldNotBeObvious")]
    public void APhrase_ShouldNotBeObvious(string password) => Passwords.IsObvious(password).Should().BeFalse();

    [TestCase("my-name-is-Alice-the-bold", "someone@example.com", "alice", TestName = "TheNicknameInside_WhateverTheCase_ShouldBeRefused")]
    [TestCase("the-kingfisher-flies-high", "kingfisher@example.com", "someone", TestName = "TheEmailsNameInside_ShouldBeRefused")]
    public void TheAccountsName_Inside_ShouldBeRefused(string password, string email, string nickname) =>
        Passwords.HoldsTheAccountsName(password, email, nickname).Should().BeTrue();

    [TestCase("a-bobsleigh-on-the-ice", "x@example.com", "bob", TestName = "ANicknameShorterThanTheRule_Inside_ShouldPass")]
    [TestCase("a-test-passphrase-here", "someone@test.com", "someone", TestName = "TheEmailsDomain_Inside_ShouldPass")]
    public void NoNameOfTheAccount_Inside_ShouldPass(string password, string email, string nickname) =>
        Passwords.HoldsTheAccountsName(password, email, nickname).Should().BeFalse();
}
