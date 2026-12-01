using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using Platform.Shared.Kernel.Domain;
using Platform.Shared.Kernel.Primitives;

namespace TurnBasedGame.IdentityService.Domain.Entities;

/// <summary>
/// An e-mail change's own way back: the link of the notice to the previous address gives it back, without a sign-in (whoever
/// changed it may have changed the password too), until <see cref="ExpiresAtUtc"/>, once. One per change — never the
/// account's security stamp (a password changed would kill it), never one per account (a second change would wipe the
/// victim's link). The record keeps the token's hash only, and the keys the account had at the change, so the way back
/// removes the ones added since.
/// </summary>
public sealed class EmailChangeRevert : AggregateRoot<Guid>
{
    public Guid AccountId { get; private set; }

    /// <summary>The address the link gives back.</summary>
    public string PreviousEmail { get; private set; } = null!;

    /// <summary>SHA-256 of the link's token, hex.</summary>
    public string TokenHash { get; private set; } = null!;

    public DateTime ChangedAtUtc { get; private set; }

    public DateTime ExpiresAtUtc { get; private set; }

    /// <summary>When the link gave the address back, or a later one stopped it; null while it works.</summary>
    public DateTime? UsedAtUtc { get; private set; }

    /// <summary>The ids (base64url) of the account's passkeys at the change: the ones added since are removed on the way back.</summary>
    public List<string> KeptPasskeyIds { get; private set; } = [];

    private EmailChangeRevert() { }

    private EmailChangeRevert(Guid id) : base(id) { }

    /// <summary>The way back of a change made at <paramref name="changedAtUtc"/>, and its token — the only copy, for the link.</summary>
    public static (EmailChangeRevert Revert, string Token) Issue(
        Guid accountId, string previousEmail, IEnumerable<string> keptPasskeyIds, DateTime changedAtUtc, TimeSpan lifetime)
    {
        var token = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
        var revert = new EmailChangeRevert(GuidV7.NewGuid())
        {
            AccountId = accountId,
            PreviousEmail = previousEmail,
            TokenHash = Hash(token),
            ChangedAtUtc = changedAtUtc,
            ExpiresAtUtc = changedAtUtc + lifetime,
            KeptPasskeyIds = [.. keptPasskeyIds]
        };
        return (revert, token);
    }

    /// <summary>Whether <paramref name="token"/> opens this way back at <paramref name="nowUtc"/>: its own, not used, not expired.</summary>
    public bool Opens(string token, DateTime nowUtc) =>
        UsedAtUtc is null
        && nowUtc < ExpiresAtUtc
        && CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Hash(token)), Encoding.ASCII.GetBytes(TokenHash));

    /// <summary>Spends the way back: it gave the address back, or an earlier change's did.</summary>
    public void Use(DateTime nowUtc) => UsedAtUtc ??= nowUtc;

    private static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
