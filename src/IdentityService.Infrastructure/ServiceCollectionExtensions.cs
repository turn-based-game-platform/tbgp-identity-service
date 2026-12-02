using System.Net.Mail;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Platform.Shared.Infrastructure;
using Platform.Shared.Infrastructure.Persistence;
using Platform.Shared.Infrastructure.Scheduling;
using Platform.Shared.Kernel.Hosting;
using Platform.Shared.Storage;
using Resend;
using TurnBasedGame.IdentityService.Application.Abstractions;
using TurnBasedGame.IdentityService.Application.Auth;
using TurnBasedGame.IdentityService.Application.Avatars;
using TurnBasedGame.IdentityService.Infrastructure.Auth;
using TurnBasedGame.IdentityService.Infrastructure.Data;
using TurnBasedGame.IdentityService.Infrastructure.Messaging;
using TurnBasedGame.IdentityService.Infrastructure.Repositories;
using TurnBasedGame.IdentityService.Infrastructure.Services;
using TurnBasedGame.IdentityService.Domain.Entities;
using TurnBasedGame.IdentityService.Domain.Repositories;

using TurnBasedGame.IdentityService.Infrastructure.Scheduling;

namespace TurnBasedGame.IdentityService.Infrastructure;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddIdentityInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        // The database of ConnectionStrings:Default, read and checked by the registration itself.
        services.AddPlatformDbContext<IdentityDbContext>(configuration);

        // The platform scheduler (Quartz, its store in this database, clustered): it runs OpenIddict's pruning of
        // tokens and authorizations (AddIdentityOpenIddict), the removal of the accounts never confirmed and that of the
        // e-mail changes' ways back past their lifetime, and the forgetting of the password lockouts' old pairs.
        services.AddPlatformScheduler(configuration)
            .AddJob<UnconfirmedAccountsJob>(UnconfirmedAccountsJob.Name)
            .AddJob<EmailRevertsJob>(EmailRevertsJob.Name)
            .AddJob<PasswordLockoutsJob>(PasswordLockoutsJob.Name);

        // The Data Protection key ring in this database, under the certificate of the settings.
        services.AddKeyRingInDatabase(configuration);

        services.AddPlatformInfrastructure();
        services.AddScoped<IDomainEventMapper, IdentityDomainEventMapper>();

        services.AddScoped<IPlayerProfileRepository, PlayerProfileRepository>();
        services.AddScoped<IEmailChangeRevertRepository, EmailChangeRevertRepository>();
        services.AddScoped<IPasswordLockoutRepository, PasswordLockoutRepository>();
        services.AddScoped<SignInGate>();
        services.AddScoped<IAccountService, AccountService>();
        services.AddScoped<IAccountPasskeys, AccountPasskeys>();

        services.AddOptions<AuthOptions>()
            .Bind(configuration.GetSection(AuthOptions.SectionName))
            .Validate(
                o => Uri.TryCreate(o.PublicAddress, UriKind.Absolute, out var address) && PublicAddress.IsAllowed(address),
                $"{AuthOptions.SectionName}:{nameof(AuthOptions.PublicAddress)} must be {PublicAddress.Requirement}.")
            .Validate(
                o => IsRsaPrivateKey(o.Keys.Signing),
                $"{AuthOptions.SectionName}:{nameof(AuthOptions.Keys)}:{nameof(TokenKeys.Signing)} must be an RSA private key in PEM.")
            .Validate(
                o => IsRsaPrivateKey(o.Keys.Encryption),
                $"{AuthOptions.SectionName}:{nameof(AuthOptions.Keys)}:{nameof(TokenKeys.Encryption)} must be an RSA private key in PEM.")
            .Validate(
                o => Uri.TryCreate(o.DefaultReturnUrl, UriKind.Absolute, out _),
                $"{AuthOptions.SectionName}:{nameof(AuthOptions.DefaultReturnUrl)} must be an absolute URL.")
            .Validate(
                o => o.AccessTokenLifetime > TimeSpan.Zero,
                $"{AuthOptions.SectionName}:{nameof(AuthOptions.AccessTokenLifetime)} must be positive.")
            .Validate(
                o => o.SignInLifetime > TimeSpan.Zero,
                $"{AuthOptions.SectionName}:{nameof(AuthOptions.SignInLifetime)} must be positive.")
            .Validate(
                o => o.UnconfirmedAccountLifetime > TimeSpan.Zero,
                $"{AuthOptions.SectionName}:{nameof(AuthOptions.UnconfirmedAccountLifetime)} must be positive.")
            .Validate(
                o => o.PasswordResetTokenLifetime > TimeSpan.Zero,
                $"{AuthOptions.SectionName}:{nameof(AuthOptions.PasswordResetTokenLifetime)} must be positive.")
            .Validate(
                o => o.PasswordResetEmailCooldown > TimeSpan.Zero,
                $"{AuthOptions.SectionName}:{nameof(AuthOptions.PasswordResetEmailCooldown)} must be positive.")
            .Validate(
                o => o.EmailChangeEmailCooldown > TimeSpan.Zero,
                $"{AuthOptions.SectionName}:{nameof(AuthOptions.EmailChangeEmailCooldown)} must be positive.")
            .Validate(
                o => o.PasskeyChangeEmailCooldown > TimeSpan.Zero,
                $"{AuthOptions.SectionName}:{nameof(AuthOptions.PasskeyChangeEmailCooldown)} must be positive.")
            .Validate(
                o => o.AddressAttemptEmailCooldown > TimeSpan.Zero,
                $"{AuthOptions.SectionName}:{nameof(AuthOptions.AddressAttemptEmailCooldown)} must be positive.")
            .Validate(
                o => o.EmailRevertLifetime > TimeSpan.Zero,
                $"{AuthOptions.SectionName}:{nameof(AuthOptions.EmailRevertLifetime)} must be positive.")
            .Validate(o => o.Lockout.MaxFailedAttempts > 0, $"{LockoutKey(nameof(LockoutLimit.MaxFailedAttempts))} must be positive.")
            .Validate(o => o.Lockout.Duration > TimeSpan.Zero, $"{LockoutKey(nameof(LockoutLimit.Duration))} must be positive.")
            .Validate(
                o => o.Lockout.MaxDuration >= o.Lockout.Duration,
                $"{LockoutKey(nameof(LockoutLimit.MaxDuration))} must be at least {LockoutKey(nameof(LockoutLimit.Duration))}.")
            .Validate(
                o => o.Lockout.ForgetAfter >= o.Lockout.MaxDuration,
                $"{LockoutKey(nameof(LockoutLimit.ForgetAfter))} must be at least {LockoutKey(nameof(LockoutLimit.MaxDuration))}.")
            .ValidateOnStart();

        // The BFFs' clients (OpenIddictClientSeeder brings the database up to them at every start) — the deployment's
        // environment, the same values the BFFs read.
        services.AddOptions<ClientsOptions>()
            .Bind(configuration.GetSection(ClientsOptions.SectionName))
            .Validate(o => IsPublicAddress(o.UserBff.RedirectUri), ClientMessage(nameof(ClientsOptions.UserBff), nameof(ClientSettings.RedirectUri), $"must be {PublicAddress.Requirement}"))
            .Validate(o => IsPublicAddress(o.UserBff.PostLogoutRedirectUri), ClientMessage(nameof(ClientsOptions.UserBff), nameof(ClientSettings.PostLogoutRedirectUri), $"must be {PublicAddress.Requirement}"))
            .Validate(o => !string.IsNullOrWhiteSpace(o.UserBff.ClientSecret), ClientMessage(nameof(ClientsOptions.UserBff), nameof(ClientSettings.ClientSecret), "is required"))
            .Validate(o => IsPublicAddress(o.AdminBff.RedirectUri), ClientMessage(nameof(ClientsOptions.AdminBff), nameof(ClientSettings.RedirectUri), $"must be {PublicAddress.Requirement}"))
            .Validate(o => IsPublicAddress(o.AdminBff.PostLogoutRedirectUri), ClientMessage(nameof(ClientsOptions.AdminBff), nameof(ClientSettings.PostLogoutRedirectUri), $"must be {PublicAddress.Requirement}"))
            .Validate(o => !string.IsNullOrWhiteSpace(o.AdminBff.ClientSecret), ClientMessage(nameof(ClientsOptions.AdminBff), nameof(ClientSettings.ClientSecret), "is required"))
            .ValidateOnStart();

        // The owner to seed while the platform has none (OwnerSeeder) — from the deployment's secrets, never committed.
        services.AddOptions<OwnerOptions>()
            .Bind(configuration.GetSection(OwnerOptions.SectionName));

        // A link's lifetime is the lifespan of the provider that issues its token: Identity's default provider confirms an
        // address — a new account's or a new one of an account — and the password reset has its own, shorter.
        services.AddOptions<DataProtectionTokenProviderOptions>()
            .Configure<IOptions<AuthOptions>>((provider, auth) => provider.TokenLifespan = auth.Value.EmailConfirmationTokenLifetime);
        services.AddOptions<PasswordResetTokenProviderOptions>()
            .Configure<IOptions<AuthOptions>>((provider, auth) => provider.TokenLifespan = auth.Value.PasswordResetTokenLifetime);

        // Every email goes through the Resend SDK, to the API address of the settings: Resend in production, its stub
        // everywhere else — one path of code in every environment.
        services.AddOptions<ResendOptions>()
            .Bind(configuration.GetSection(ResendOptions.SectionName))
            .Validate(o => IsPublicAddress(o.ApiUrl), ResendMessage(nameof(ResendOptions.ApiUrl), $"must be {PublicAddress.Requirement}"))
            .Validate(o => !string.IsNullOrWhiteSpace(o.ApiKey), ResendMessage(nameof(ResendOptions.ApiKey), "is required"))
            .Validate(o => MailAddress.TryCreate(o.SenderEmail, out _), ResendMessage(nameof(ResendOptions.SenderEmail), "must be an email address"))
            .Validate(o => !string.IsNullOrWhiteSpace(o.Templates.Confirmation), ResendMessage($"{nameof(ResendOptions.Templates)}:{nameof(EmailTemplates.Confirmation)}", "is required"))
            .Validate(o => !string.IsNullOrWhiteSpace(o.Templates.PasswordReset), ResendMessage($"{nameof(ResendOptions.Templates)}:{nameof(EmailTemplates.PasswordReset)}", "is required"))
            .Validate(o => !string.IsNullOrWhiteSpace(o.Templates.PasswordResetNotice), ResendMessage($"{nameof(ResendOptions.Templates)}:{nameof(EmailTemplates.PasswordResetNotice)}", "is required"))
            .Validate(o => !string.IsNullOrWhiteSpace(o.Templates.EmailChange), ResendMessage($"{nameof(ResendOptions.Templates)}:{nameof(EmailTemplates.EmailChange)}", "is required"))
            .Validate(o => !string.IsNullOrWhiteSpace(o.Templates.EmailChangeNotice), ResendMessage($"{nameof(ResendOptions.Templates)}:{nameof(EmailTemplates.EmailChangeNotice)}", "is required"))
            .Validate(o => !string.IsNullOrWhiteSpace(o.Templates.PasskeyAddition), ResendMessage($"{nameof(ResendOptions.Templates)}:{nameof(EmailTemplates.PasskeyAddition)}", "is required"))
            .Validate(o => !string.IsNullOrWhiteSpace(o.Templates.PasskeyRemoval), ResendMessage($"{nameof(ResendOptions.Templates)}:{nameof(EmailTemplates.PasskeyRemoval)}", "is required"))
            .Validate(o => !string.IsNullOrWhiteSpace(o.Templates.AddressAttemptNotice), ResendMessage($"{nameof(ResendOptions.Templates)}:{nameof(EmailTemplates.AddressAttemptNotice)}", "is required"))
            .Validate(o => o.Timeout > TimeSpan.Zero, ResendMessage(nameof(ResendOptions.Timeout), "must be positive"))
            .ValidateOnStart();
        services.AddResend(_ => { })
            .ConfigureHttpClient((provider, client) => client.Timeout = provider.GetRequiredService<IOptions<ResendOptions>>().Value.Timeout);
        services.AddOptions<ResendClientOptions>()
            .Configure<IOptions<ResendOptions>>((client, resend) =>
            {
                client.ApiUrl = resend.Value.ApiUrl;
                client.ApiToken = resend.Value.ApiKey;

                // A failed call comes back in the response, which every caller reads; by default the SDK throws instead.
                client.ThrowExceptions = false;
            });
        services.AddScoped<IEmailSender, ResendEmailSender>();

        // The avatars: their bucket, created at start, and their images, made on Skia.
        services.AddPlatformObjectStorage(configuration, IdentityStorage.Bucket);
        services.AddSingleton<IAvatarImages, SkiaAvatarImages>();

        // ASP.NET Core Identity — the accounts; each player is its account's, under the account's id.
        services.AddIdentity<IdentityUser<Guid>, IdentityRole<Guid>>(options =>
            {
                options.User.RequireUniqueEmail = true;
                options.Password.RequiredLength = Passwords.MinLength;
                options.Password.RequireDigit = false;
                options.Password.RequireNonAlphanumeric = false;
                options.Password.RequireUppercase = false;
                options.Password.RequireLowercase = false;
                options.Tokens.PasswordResetTokenProvider = PasswordResetTokenProvider.ProviderName;

                // Wrong passwords lock the pair of an account and a client network (PasswordLockout), never the account — a
                // stranger's guesses would lock its owner out. Identity's own lockout is off for every account, so nothing
                // counts twice and no framework path locks an account.
                options.Lockout.AllowedForNewUsers = false;

                // The schema with the passkeys' table, which the context's model is built by.
                options.Stores.SchemaVersion = IdentityDbContext.IdentitySchema;
            })
            .AddEntityFrameworkStores<IdentityDbContext>()
            .AddUserStore<AccountStore>()
            .AddDefaultTokenProviders()
            .AddTokenProvider<PasswordResetTokenProvider>(PasswordResetTokenProvider.ProviderName);

        // Passkeys — decisions of security, not an operator's: bound to this service's public host; the person verified on
        // the device; a key the browser can find by itself, so a sign-in asks for no address (which would tell whether an
        // address has keys); no attestation asked — nothing of the device is wanted.
        services.AddOptions<IdentityPasskeyOptions>()
            .Configure<IOptions<AuthOptions>>((passkeys, auth) =>
            {
                passkeys.ServerDomain = new Uri(auth.Value.PublicAddress).Host;
                passkeys.UserVerificationRequirement = "required";
                passkeys.ResidentKeyRequirement = "required";
                passkeys.AttestationConveyancePreference = "none";
            });

        // The sign-in here carries the account's security stamp and is checked against it at every use — the cookie is
        // read only when an app asks for a sign-in — so a changed password, reset or e-mail address ends every other
        // sign-in at once; it lives Auth:SignInLifetime without use. Each check rebuilds the principal, which keeps how and
        // when the sign-in was made only when told to.
        services.Configure<SecurityStampValidatorOptions>(options =>
        {
            options.ValidationInterval = TimeSpan.Zero;
            options.OnRefreshingPrincipal = context =>
            {
                SignInClaims.Carry(context.CurrentPrincipal, context.NewPrincipal);
                return Task.CompletedTask;
            };
        });
        services.AddOptions<CookieAuthenticationOptions>(IdentityConstants.ApplicationScheme)
            .Configure<IOptions<AuthOptions>>((cookie, auth) =>
            {
                cookie.ExpireTimeSpan = auth.Value.SignInLifetime;
                cookie.SlidingExpiration = true;
            });

        return services;
    }

    private static bool IsRsaPrivateKey(string pem)
    {
        if (string.IsNullOrWhiteSpace(pem))
        {
            return false;
        }

        try
        {
            using var rsa = RSA.Create();
            rsa.ImportFromPem(pem);

            // A public key imports too; only a private one can sign and decrypt.
            _ = rsa.ExportParameters(includePrivateParameters: true);
            return true;
        }
        catch (Exception exception) when (exception is ArgumentException or CryptographicException)
        {
            return false;
        }
    }

    private static bool IsPublicAddress(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var address) && PublicAddress.IsAllowed(address);

    private static string LockoutKey(string key) => $"{AuthOptions.SectionName}:{nameof(AuthOptions.Lockout)}:{key}";

    private static string ClientMessage(string client, string key, string rule) =>
        $"{ClientsOptions.SectionName}:{client}:{key} {rule}.";

    private static string ResendMessage(string key, string rule) =>
        $"{ResendOptions.SectionName}:{key} {rule}.";
}
