using Platform.Shared.Kernel.Primitives;

namespace TurnBasedGame.IdentityService.Domain.Errors;

public static class DomainErrors
{
    public static class PlayerProfile
    {
        public static Error NotFound(Guid playerId) =>
            new("PlayerProfile.NotFound", $"Player profile with ID '{playerId}' was not found.",
                new Dictionary<string, object> { ["playerId"] = playerId });

        public static Error NotFoundByUserId(Guid userId) =>
            new("PlayerProfile.NotFoundByUserId", $"Player profile for user '{userId}' was not found.",
                new Dictionary<string, object> { ["userId"] = userId });

        public static Error DisplayNameEmpty() =>
            new("PlayerProfile.DisplayNameEmpty", "Display name cannot be empty.");

        public static Error DisplayNameTooLong(int length) =>
            new("PlayerProfile.DisplayNameTooLong", $"Display name is too long ({length} chars, max 50).",
                new Dictionary<string, object> { ["length"] = length, ["maxLength"] = 50 });

        public static Error AlreadyBanned(Guid playerId) =>
            new("PlayerProfile.AlreadyBanned", $"Player '{playerId}' is already banned.",
                new Dictionary<string, object> { ["playerId"] = playerId });

        public static Error NotBanned(Guid playerId) =>
            new("PlayerProfile.NotBanned", $"Player '{playerId}' is not banned.",
                new Dictionary<string, object> { ["playerId"] = playerId });

        public static Error AlreadyDeactivated(Guid playerId) =>
            new("PlayerProfile.AlreadyDeactivated", $"Player '{playerId}' is already deactivated.",
                new Dictionary<string, object> { ["playerId"] = playerId });

        public static Error NotDeactivated(Guid playerId) =>
            new("PlayerProfile.NotDeactivated", $"Player '{playerId}' is not deactivated.",
                new Dictionary<string, object> { ["playerId"] = playerId });
    }

    public static class Account
    {
        public static Error EmailAlreadyExists(string email) =>
            new("Account.EmailAlreadyExists", $"An account with email '{email}' already exists.",
                new Dictionary<string, object> { ["email"] = email });

        public static Error InvalidCredentials() =>
            new("Account.InvalidCredentials", "Invalid email or password.");

        public static Error Banned() =>
            new("Account.Banned", "This account has been banned.");

        public static Error Deactivated() =>
            new("Account.Deactivated", "This account has been deactivated.");

        public static Error EmailNotConfirmed() =>
            new("Account.EmailNotConfirmed", "Email address is not confirmed.");
    }
}
