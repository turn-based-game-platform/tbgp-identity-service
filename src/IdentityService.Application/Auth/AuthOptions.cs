using TurnBasedGame.IdentityService.Domain.Entities;

namespace TurnBasedGame.IdentityService.Application.Auth;

/// <summary>
/// The account pages' settings, bound from the "Auth" configuration section.
/// </summary>
public sealed class AuthOptions
{
    public const string SectionName = "Auth";

    /// <summary>
    /// This service's public address — where browsers reach its pages and the BFFs its OpenID Connect endpoints: the
    /// issuer of its tokens and the base of the confirmation link. https, or plain http only when it is local; checked at
    /// startup. Its scheme decides whether the endpoints take only https requests.
    /// </summary>
    public string PublicAddress { get; init; } = string.Empty;

    /// <summary>The keys of this service's tokens — the deployment's secrets; checked at startup.</summary>
    public TokenKeys Keys { get; init; } = new();

    /// <summary>Whether <see cref="PublicAddress"/> is https: the endpoints then take only https requests.</summary>
    public bool IsPublicAddressHttps =>
        Uri.TryCreate(PublicAddress, UriKind.Absolute, out var address) && address.Scheme == Uri.UriSchemeHttps;

    /// <summary>
    /// Where a sign-in lands when it carries no return address to follow — the player app. An absolute URL
    /// (this service has no page of its own to land on); checked at startup.
    /// </summary>
    public string DefaultReturnUrl { get; init; } = string.Empty;

    /// <summary>At most one confirmation email per account within this period (registration included).</summary>
    public TimeSpan ConfirmationEmailCooldown { get; init; } = TimeSpan.FromSeconds(60);

    /// <summary>
    /// How long a link confirming an e-mail address stays valid — a new account's, and a new address of an account. It is
    /// the lifespan of ASP.NET Identity's default data-protection token provider, which issues both tokens (the password
    /// reset has a provider of its own, <see cref="PasswordResetTokenLifetime"/>).
    /// </summary>
    public TimeSpan EmailConfirmationTokenLifetime { get; init; } = TimeSpan.FromDays(1);

    /// <summary>
    /// At most one link to a new e-mail address per account within this period, whatever the address — each is an email,
    /// from a budget the provider keeps small.
    /// </summary>
    public TimeSpan EmailChangeEmailCooldown { get; init; }

    /// <summary>
    /// At most one link changing an account's passkeys within this period — the emails go to the account's own address, so
    /// it stays short: only a flood is held back.
    /// </summary>
    public TimeSpan PasskeyChangeEmailCooldown { get; init; }

    /// <summary>At most one password reset email per account within this period: anyone who knows an address could ask.</summary>
    public TimeSpan PasswordResetEmailCooldown { get; init; }

    /// <summary>
    /// At most one email telling an account someone tried its address within this period, whatever was tried: anyone who
    /// knows an address could try it again and again.
    /// </summary>
    public TimeSpan AddressAttemptEmailCooldown { get; init; }

    /// <summary>
    /// How long the link giving an account's previous address back works after a change — short: an address its owner left
    /// on purpose (an abandoned or stolen mailbox) must not take the account back later.
    /// </summary>
    public TimeSpan EmailRevertLifetime { get; init; }

    /// <summary>
    /// How long a password reset link stays valid — the lifespan of its own token provider, shorter than a confirmation
    /// link's: the link opens the account. A reset kills it earlier (it changes the account's security stamp).
    /// </summary>
    public TimeSpan PasswordResetTokenLifetime { get; init; }

    /// <summary>
    /// How long an access token lives. Every service validates it on its own and never asks this one, so a ban or a
    /// removed role reaches a signed-in player only when the token is renewed — it stays short. A BFF
    /// renews it a minute before it expires.
    /// </summary>
    public TimeSpan AccessTokenLifetime { get; init; } = TimeSpan.FromMinutes(5);

    /// <summary>
    /// How long the sign-in here (this service's cookie) lives without use. It only lets an app's sign-in through without
    /// the password — the player's session is the app's — so it stays short: a sign-in left in someone else's browser
    /// lives no longer.
    /// </summary>
    public TimeSpan SignInLifetime { get; init; }

    /// <summary>
    /// How long an account whose address was never confirmed lives — then it is removed, its address and nickname free: it
    /// cannot hold someone's address or name for good.
    /// </summary>
    public TimeSpan UnconfirmedAccountLifetime { get; init; }

    /// <summary>
    /// When wrong passwords lock the pair of an account and a client network, and for how long. A locked pair gets the same
    /// answer as a wrong password, so the lock reveals nothing; the right password forgets the pair's wrong ones.
    /// </summary>
    public LockoutLimit Lockout { get; init; } = new();

    /// <summary>
    /// Attempts at a password per client network — signing in, changing it, setting it by a reset link, asking to change
    /// the e-mail address (which takes it) and changing it by its link, together: the main guard against guessing passwords.
    /// </summary>
    public AttemptLimit SignInLimit { get; init; } = new() { PermitLimit = 10, Window = TimeSpan.FromMinutes(1) };

    /// <summary>
    /// Registrations and requests for the confirmation email again and for a reset link, together, per client network:
    /// each sends an email to an address the visitor names.
    /// </summary>
    public AttemptLimit RegistrationLimit { get; init; } = new() { PermitLimit = 5, Window = TimeSpan.FromMinutes(15) };
}

/// <summary>The RSA private keys of the tokens, in PEM: the same in every instance and across restarts.</summary>
public sealed class TokenKeys
{
    /// <summary>Signs every token; the services check the signature by its public part, published in the key set.</summary>
    public string Signing { get; init; } = string.Empty;

    /// <summary>Encrypts the tokens only this service reads back: the authorization codes and the refresh tokens.</summary>
    public string Encryption { get; init; } = string.Empty;
}

/// <summary>
/// The lock of a pair of an account and a client network (an IPv4 address, an IPv6 /64): the pair, not the account, so a
/// stranger's guesses never lock the account's owner out from another network. Each key is required, checked at start.
/// </summary>
public sealed class LockoutLimit
{
    /// <summary>Wrong passwords in a row that lock the pair.</summary>
    public int MaxFailedAttempts { get; init; }

    /// <summary>How long the pair's first lock lasts; each next one twice the one before.</summary>
    public TimeSpan Duration { get; init; }

    /// <summary>The longest a lock lasts, however many came before it.</summary>
    public TimeSpan MaxDuration { get; init; }

    /// <summary>
    /// How long after its last wrong password a pair is forgotten, its locks with it — at least <see cref="MaxDuration"/>,
    /// so no lock is cut short.
    /// </summary>
    public TimeSpan ForgetAfter { get; init; }

    /// <summary>The rule a pair is locked by.</summary>
    public LockoutRule Rule => new(MaxFailedAttempts, Duration, MaxDuration);
}

/// <summary>At most <see cref="PermitLimit"/> attempts per <see cref="Window"/> (a fixed window).</summary>
public sealed class AttemptLimit
{
    public int PermitLimit { get; init; }

    public TimeSpan Window { get; init; }
}
