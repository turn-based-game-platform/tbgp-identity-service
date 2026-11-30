using Platform.Shared.Kernel.Primitives;

namespace TurnBasedGame.IdentityService.Application.Abstractions;

/// <summary>
/// An account's passkeys, kept by the account system (ASP.NET Core Identity): what this service asks of them, free of
/// Identity's types. A key is named by its credential id in base64url. Implemented in Infrastructure.
/// </summary>
public interface IAccountPasskeys
{
    /// <summary>The account's keys, the oldest first.</summary>
    Task<IReadOnlyList<AccountPasskey>> ListAsync(Guid userId, CancellationToken ct = default);

    /// <summary>One of the account's keys, if it has it.</summary>
    Task<AccountPasskey?> FindAsync(Guid userId, string passkeyId, CancellationToken ct = default);

    /// <summary>
    /// A token for the link that carries out a change of the account's keys, named by <paramref name="purpose"/> — bound
    /// to the account's security stamp, living a confirmation link's lifetime.
    /// </summary>
    Task<string> GenerateChangeTokenAsync(Guid userId, string purpose, CancellationToken ct = default);

    /// <summary>Whether the token carries out the change <paramref name="purpose"/> names for this account now.</summary>
    Task<bool> IsChangeTokenValidAsync(Guid userId, string purpose, string token, CancellationToken ct = default);

    /// <summary>
    /// The options of a new key for the browser's <c>navigator.credentials.create()</c>, as JSON; the ceremony's challenge
    /// is kept for this browser alone, for a few minutes.
    /// </summary>
    Task<string> MakeCreationOptionsAsync(Guid userId, CancellationToken ct = default);

    /// <summary>
    /// Keeps the key the browser made in this browser's ceremony (<paramref name="credentialJson"/> — what
    /// <c>navigator.credentials.create()</c> returned) under <paramref name="name"/>; a key the ceremony did not make for
    /// this account is <c>Account.PasskeyNotCreated</c>. The key's raw registration data is not kept.
    /// </summary>
    Task<Result> AddAsync(Guid userId, string credentialJson, string name, CancellationToken ct = default);

    /// <summary>Removes the account's key under a new security stamp: the account's sign-ins here end.</summary>
    Task RemoveAsync(Guid userId, string passkeyId, CancellationToken ct = default);
}

/// <summary>A key of an account: its id (base64url), the name its owner gave it, and when it was added.</summary>
public sealed record AccountPasskey(string Id, string Name, DateTimeOffset AddedAt);
