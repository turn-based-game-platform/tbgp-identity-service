using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace TurnBasedGame.IdentityService.Infrastructure.Auth;

/// <summary>
/// The tokens of the password reset's links: Identity's own data-protection tokens — bound to the account's security
/// stamp, so a reset, which changes it, kills every link sent before — under a protector and a lifetime of their own
/// (<see cref="PasswordResetTokenProviderOptions"/>), shorter than a confirmation link's: a reset link opens the account.
/// </summary>
public sealed class PasswordResetTokenProvider(
    IDataProtectionProvider dataProtectionProvider,
    IOptions<PasswordResetTokenProviderOptions> options,
    ILogger<DataProtectorTokenProvider<IdentityUser<Guid>>> logger)
    : DataProtectorTokenProvider<IdentityUser<Guid>>(dataProtectionProvider, options, logger)
{
    /// <summary>The provider's name among Identity's token providers, and its tokens' protector's purpose.</summary>
    public const string ProviderName = "PasswordReset";
}

/// <summary>The reset tokens' own options: their purpose apart from every other token, their lifetime (<c>Auth:PasswordResetTokenLifetime</c>).</summary>
public sealed class PasswordResetTokenProviderOptions : DataProtectionTokenProviderOptions
{
    public PasswordResetTokenProviderOptions() => Name = PasswordResetTokenProvider.ProviderName;
}
