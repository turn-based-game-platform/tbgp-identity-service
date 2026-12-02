using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Platform.Shared.Kernel.Primitives;
using TurnBasedGame.IdentityService.Domain.Errors;
using TurnBasedGame.IdentityService.Domain.Repositories;
using TurnBasedGame.IdentityService.Infrastructure.Logging;

namespace TurnBasedGame.IdentityService.Infrastructure.Auth;

/// <summary>
/// What stops an account that proved itself — banned, deactivated, its address not confirmed yet, in that order — at every
/// way in: a sign-in by its password or a passkey, an app's authorization on the sign-in here, a refresh of an app's
/// tokens. The pages of one's own account take the sign-in here alone: a ban and a deactivation renew the account's
/// security stamp, which ends that sign-in at once. Each refusal is a line naming the account: a banned or deactivated
/// account is a Warning, one not confirmed yet Information.
/// </summary>
public sealed class SignInGate(IPlayerProfileRepository profiles, ILogger<SignInGate> logger)
{
    /// <summary>Why <paramref name="account"/> may not get in, or null when it may.</summary>
    public async Task<Error?> RefusalAsync(IdentityUser<Guid> account, CancellationToken ct = default)
    {
        // A deactivated player is hidden from every other read; the gate reads past that, to refuse it.
        var profile = await profiles.GetForSignInAsync(account.Id, ct);
        if (profile is { IsBanned: true })
        {
            IdentityLog.BannedAccountRefused(logger, account.Id);
            return DomainErrors.Account.Banned();
        }

        if (profile is { IsDeleted: true })
        {
            IdentityLog.DeactivatedAccountRefused(logger, account.Id);
            return DomainErrors.Account.Deactivated();
        }

        if (!account.EmailConfirmed)
        {
            IdentityLog.UnconfirmedAccountRefused(logger, account.Id);
            return DomainErrors.Account.EmailNotConfirmed();
        }

        return null;
    }
}
