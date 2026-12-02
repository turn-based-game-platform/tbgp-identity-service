using Platform.Shared.Kernel.Primitives;

namespace TurnBasedGame.IdentityService.Domain.Errors;

public static class DomainErrors
{
    public static class PlayerProfile
    {
        /// <summary>
        /// A profile no one may reach — missing, not confirmed yet, or deactivated: one answer, so a caller learns
        /// nothing of an account players do not see.
        /// </summary>
        public const string NotFoundCode = "PlayerProfile.NotFound";

        public static Error NotFound(Guid playerId) =>
            new(NotFoundCode, $"Player profile with ID '{playerId}' was not found.",
                new Dictionary<string, object> { ["playerId"] = playerId }, DomainErrorKind.NotFound);

        public static Error NicknameEmpty() =>
            new("PlayerProfile.NicknameEmpty", "Nickname cannot be empty.", kind: DomainErrorKind.Validation);

        public static Error NicknameTooShort(int length) =>
            new("PlayerProfile.NicknameTooShort", $"Nickname is too short ({length} chars, min {Entities.Nicknames.MinLength}).",
                new Dictionary<string, object> { ["length"] = length, ["minLength"] = Entities.Nicknames.MinLength }, DomainErrorKind.Validation);

        public static Error NicknameTooLong(int length) =>
            new("PlayerProfile.NicknameTooLong", $"Nickname is too long ({length} chars, max {Entities.Nicknames.MaxLength}).",
                new Dictionary<string, object> { ["length"] = length, ["maxLength"] = Entities.Nicknames.MaxLength }, DomainErrorKind.Validation);

        public const string NicknameInvalidCode = "PlayerProfile.NicknameInvalid";

        public const string NicknameInvalidMessage =
            "A nickname may hold only Latin letters, digits, '_', '-' and '.'.";

        public static Error NicknameInvalid() =>
            new(NicknameInvalidCode, NicknameInvalidMessage, kind: DomainErrorKind.Validation);

        public const string NicknameReservedCode = "PlayerProfile.NicknameReserved";

        public const string NicknameReservedMessage = "This nickname is kept for the platform.";

        // The nickname is public, yet the text names none: the client sent it, and params carry it back.
        public static Error NicknameTaken(string nickname) =>
            new("PlayerProfile.NicknameTaken", "This nickname is taken.",
                new Dictionary<string, object> { ["nickname"] = nickname }, DomainErrorKind.Conflict);

        public static Error DisplayNameTooLong(int length) =>
            new("PlayerProfile.DisplayNameTooLong", $"Display name is too long ({length} chars, max {Entities.DisplayNames.MaxLength}).",
                new Dictionary<string, object> { ["length"] = length, ["maxLength"] = Entities.DisplayNames.MaxLength }, DomainErrorKind.Validation);

        public const string DisplayNameInvalidCode = "PlayerProfile.DisplayNameInvalid";

        public const string DisplayNameInvalidMessage =
            "A display name may not hold a control character or a mark that turns the direction of the text.";

        public static Error DisplayNameInvalid() =>
            new(DisplayNameInvalidCode, DisplayNameInvalidMessage, kind: DomainErrorKind.Validation);

        public static Error AlreadyBanned(Guid playerId) =>
            new("PlayerProfile.AlreadyBanned", $"Player '{playerId}' is already banned.",
                new Dictionary<string, object> { ["playerId"] = playerId }, DomainErrorKind.Conflict);

        public static Error NotBanned(Guid playerId) =>
            new("PlayerProfile.NotBanned", $"Player '{playerId}' is not banned.",
                new Dictionary<string, object> { ["playerId"] = playerId }, DomainErrorKind.Conflict);

        public static Error AlreadyDeactivated(Guid playerId) =>
            new("PlayerProfile.AlreadyDeactivated", $"Player '{playerId}' is already deactivated.",
                new Dictionary<string, object> { ["playerId"] = playerId }, DomainErrorKind.Conflict);

        public static Error NotDeactivated(Guid playerId) =>
            new("PlayerProfile.NotDeactivated", $"Player '{playerId}' is not deactivated.",
                new Dictionary<string, object> { ["playerId"] = playerId }, DomainErrorKind.Conflict);

        public static Error ConfirmationEmailCoolingDown(Guid playerId) =>
            new("PlayerProfile.ConfirmationEmailCoolingDown", $"A confirmation email for player '{playerId}' was requested moments ago.",
                new Dictionary<string, object> { ["playerId"] = playerId }, DomainErrorKind.Conflict);

        public static Error PasswordResetEmailCoolingDown(Guid playerId) =>
            new("PlayerProfile.PasswordResetEmailCoolingDown", $"A password reset email for player '{playerId}' was requested moments ago.",
                new Dictionary<string, object> { ["playerId"] = playerId }, DomainErrorKind.Conflict);
    }

    public static class Avatar
    {
        /// <summary>No image to show: the player has no avatar, or players do not see the player — one answer for both.</summary>
        public const string NotFoundCode = "Avatar.NotFound";

        public static Error NotFound(Guid playerId) =>
            new(NotFoundCode, $"Player '{playerId}' has no avatar to show.",
                new Dictionary<string, object> { ["playerId"] = playerId }, DomainErrorKind.NotFound);
    }

    public static class Roles
    {
        public static Error Protected(Guid playerId) =>
            new("Roles.Protected", $"Player '{playerId}' is an admin or the owner and cannot be banned or deactivated (the owner takes the admin role first).",
                new Dictionary<string, object> { ["playerId"] = playerId }, DomainErrorKind.Forbidden);

        public static Error OwnerFixed(Guid playerId) =>
            new("Roles.OwnerFixed", $"Player '{playerId}' is the owner, whose rights do not change.",
                new Dictionary<string, object> { ["playerId"] = playerId }, DomainErrorKind.Conflict);

        public static Error NotEligible(Guid playerId) =>
            new("Roles.NotEligible", $"Player '{playerId}' is not confirmed, banned or deactivated and cannot be made an admin.",
                new Dictionary<string, object> { ["playerId"] = playerId }, DomainErrorKind.Conflict);

        public static Error OwnerCannotDeactivate() =>
            new("Roles.OwnerCannotDeactivate", "The owner's account cannot be deactivated: the platform would be left without its owner.",
                kind: DomainErrorKind.Conflict);
    }

    public static class Account
    {
        public const string PasswordObviousCode = "Account.PasswordObvious";

        public const string PasswordObviousMessage =
            "The password is too easy to guess: repeated characters, sequences and keyboard rows make up most of it.";

        public const string PasswordHoldsNameCode = "Account.PasswordHoldsName";

        public const string PasswordHoldsNameMessage =
            "The password must not contain the nickname or the name of the e-mail address.";

        public static Error PasswordHoldsName() =>
            new(PasswordHoldsNameCode, PasswordHoldsNameMessage, kind: DomainErrorKind.Validation);

        public const string PasswordUnchangedCode = "Account.PasswordUnchanged";

        public const string PasswordUnchangedMessage = "The new password must differ from the current one.";

        public static Error PasswordUnchanged() =>
            new(PasswordUnchangedCode, PasswordUnchangedMessage, kind: DomainErrorKind.Validation);

        /// <summary>
        /// A password reset link that sets nothing — forged, expired, used, or the account's sign-in changed since: one
        /// answer, which says nothing of the account behind it.
        /// </summary>
        public static Error InvalidResetLink() =>
            new("Account.InvalidResetLink", "The link is invalid, expired or already used.", kind: DomainErrorKind.Validation);

        // A locked pair of the account and a network is answered so too, as the sign-in answers it: as a wrong password.
        public static Error CurrentPasswordWrong() =>
            new("Account.CurrentPasswordWrong", "The current password is wrong.", kind: DomainErrorKind.Validation);

        public const string EmailUnchangedMessage = "The new address is the one the account signs in with already.";

        public static Error EmailUnchanged() =>
            new("Account.EmailUnchanged", EmailUnchangedMessage, kind: DomainErrorKind.Validation);

        // The account's own state, told to its owner: whatever the address asked, the cooldown is the account's.
        public static Error EmailChangeCoolingDown(TimeSpan cooldown) =>
            new("Account.EmailChangeCoolingDown",
                $"A link to confirm a new address was sent less than {cooldown.TotalMinutes:0} minutes ago; ask for another once they have passed.",
                new Dictionary<string, object> { ["cooldownMinutes"] = (int)cooldown.TotalMinutes }, DomainErrorKind.Conflict);

        public const string PasskeyChangeCoolingDownMessage = "A link to change your passkeys was sent moments ago; ask again a little later.";

        public static Error PasskeyChangeCoolingDown() =>
            new("Account.PasskeyChangeCoolingDown", PasskeyChangeCoolingDownMessage, kind: DomainErrorKind.Conflict);

        public const string TooManyPasskeysMessage = "The account keeps as many passkeys as it may; remove one to add another.";

        public static Error TooManyPasskeys() =>
            new("Account.TooManyPasskeys", TooManyPasskeysMessage,
                new Dictionary<string, object> { ["maxPasskeys"] = Entities.Passkeys.MaxPerAccount }, DomainErrorKind.Conflict);

        public const string PasskeySignInFailedMessage = "The passkey did not sign you in.";

        // A key no account keeps, one signed for another ceremony or a forged answer: one answer for all.
        public static Error PasskeySignInFailed() =>
            new("Account.PasskeySignInFailed", PasskeySignInFailedMessage, kind: DomainErrorKind.Unauthorized);

        public const string PasskeyChangeNeedsAPasskeyMessage =
            "The passkeys of an account with admin rights change only in a sign-in with one of them: sign in with a passkey first.";

        /// <summary>
        /// An account with admin rights that holds a key changes its keys only signed in with one: a mailbox that resets the
        /// password must not swap them for its own.
        /// </summary>
        public static Error PasskeyChangeNeedsAPasskey() =>
            new("Account.PasskeyChangeNeedsAPasskey", PasskeyChangeNeedsAPasskeyMessage, kind: DomainErrorKind.Forbidden);

        public static Error PasskeyNotFound() =>
            new("Account.PasskeyNotFound", "The account has no such passkey.", kind: DomainErrorKind.NotFound);

        public const string PasskeyNotCreatedMessage = "The passkey could not be added; try again.";

        // What the browser sent was not a key this ceremony made — refused, cancelled or forged: one answer, the link kept.
        public static Error PasskeyNotCreated() =>
            new("Account.PasskeyNotCreated", PasskeyNotCreatedMessage, kind: DomainErrorKind.Validation);

        /// <summary>
        /// A link changing the passkeys that changes nothing — forged, expired, used, replaced by a newer request, or another
        /// account's: one answer for all.
        /// </summary>
        public static Error InvalidPasskeyLink() =>
            new("Account.InvalidPasskeyLink", "The link is invalid, expired or already used.", kind: DomainErrorKind.Validation);

        /// <summary>
        /// A link changing the e-mail address that changes nothing — forged, expired, used, the account's sign-in changed
        /// since, another account's, or the address taken meanwhile: one answer for all.
        /// </summary>
        public static Error InvalidEmailChangeLink() =>
            new("Account.InvalidEmailChangeLink", "The link is invalid, expired or already used.", kind: DomainErrorKind.Validation);

        /// <summary>The operator's recovery to an address another account holds — the operator is told; no visitor ever is.</summary>
        public static Error AddressHeld() =>
            new("Account.AddressHeld", "The address belongs to another account.", kind: DomainErrorKind.Conflict);

        public static Error InvalidCredentials() =>
            new("Account.InvalidCredentials", "Invalid email or password.", kind: DomainErrorKind.Unauthorized);

        public static Error Banned() =>
            new("Account.Banned", "This account has been banned.", kind: DomainErrorKind.Forbidden);

        public static Error Deactivated() =>
            new("Account.Deactivated", "This account has been deactivated.", kind: DomainErrorKind.Forbidden);

        public static Error EmailNotConfirmed() =>
            new("Account.EmailNotConfirmed", "Email address is not confirmed.", kind: DomainErrorKind.Forbidden);

        public static Error InvalidConfirmationToken() =>
            new("Account.InvalidConfirmationToken", "Invalid or expired confirmation token.", kind: DomainErrorKind.Validation);

        // The account system's refusal (a password it does not take, an address it finds invalid, ...) as a validation error,
        // under the account system's own code prefixed "Account.".
        public static Error IdentityFailure(string code, string description) =>
            new($"Account.{code}", description, kind: DomainErrorKind.Validation);
    }
}
