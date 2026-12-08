using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using TurnBasedGame.IdentityService.Infrastructure.Data;

namespace TurnBasedGame.IdentityService.Infrastructure.Auth;

/// <summary>
/// The Data Protection key ring — the keys behind the sign-in cookie, the anti-forgery tokens and the tokens of the
/// emailed links — in this service's database, under its own application name: what one instance issued another reads,
/// and a restart or a new container loses none of it. Each key is encrypted under the certificate of the settings
/// (<see cref="KeyRingOptions"/>), so a copy of the database alone forges nothing.
/// </summary>
public static class KeyRing
{
    /// <summary>The application name the keys are bound to: every instance of this service, and only they, share them.</summary>
    public const string ApplicationName = "identity-service";

    /// <summary>
    /// Keeps the key ring in the database, under the certificate of the <c>DataProtection</c> section — read and checked
    /// here, as the framework takes the certificate itself at registration.
    /// </summary>
    /// <exception cref="OptionsValidationException">The certificate or its key is missing or invalid; the message names the key.</exception>
    public static IServiceCollection AddKeyRingInDatabase(this IServiceCollection services, IConfiguration configuration)
    {
        var settings = configuration.GetSection(KeyRingOptions.SectionName).Get<KeyRingOptions>() ?? new KeyRingOptions();
        var certificate = Certificate(settings);

        services.AddDataProtection()
            .SetApplicationName(ApplicationName)
            .PersistKeysToDbContext<IdentityDbContext>()
            .ProtectKeysWithCertificate(certificate);

        return services;
    }

    private static X509Certificate2 Certificate(KeyRingOptions settings)
    {
        // The certificate is read alone first, then with its key, so a failure names the setting at fault.
        try
        {
            X509Certificate2.CreateFromPem(settings.Certificate).Dispose();
        }
        catch (Exception exception) when (exception is ArgumentException or CryptographicException)
        {
            throw Invalid(nameof(KeyRingOptions.Certificate), "a certificate in PEM");
        }

        const string keyRule = "the certificate's RSA private key in PEM";
        X509Certificate2 certificate;
        try
        {
            certificate = X509Certificate2.CreateFromPem(settings.Certificate, settings.CertificateKey);
        }
        catch (Exception exception) when (exception is ArgumentException or CryptographicException)
        {
            throw Invalid(nameof(KeyRingOptions.CertificateKey), keyRule);
        }

        // The keys are encrypted with RSA (XML encryption under the certificate): another kind of key cannot do it.
        using var key = certificate.GetRSAPrivateKey();
        if (key is null)
        {
            certificate.Dispose();
            throw Invalid(nameof(KeyRingOptions.CertificateKey), keyRule);
        }

        return certificate;
    }

    private static OptionsValidationException Invalid(string key, string rule) =>
        new(KeyRingOptions.SectionName, typeof(KeyRingOptions), [$"{KeyRingOptions.SectionName}:{key} must be {rule}."]);
}
