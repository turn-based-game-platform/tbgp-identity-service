using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TurnBasedGame.IdentityService.Application.Abstractions;
using TurnBasedGame.IdentityService.Infrastructure.Logging;

namespace TurnBasedGame.IdentityService.Infrastructure.Services;

/// <summary>
/// Development-only email sender that writes the confirmation URL to a local file
/// instead of calling a real provider. Used in Development so E2E tests (and manual
/// dev) never send real emails through Resend. The file path is configurable via
/// <see cref="DevEmailOptions.OutputPath"/>.
/// </summary>
public sealed class FileEmailSender(
    IOptions<DevEmailOptions> options,
    ILogger<FileEmailSender> logger) : IEmailSender
{
    private readonly DevEmailOptions _options = options.Value;

    public Task SendConfirmationAsync(string email, string confirmationUrl, CancellationToken ct = default)
    {
        var directory = _options.OutputPath;
        Directory.CreateDirectory(directory);

        // One file per email: the E2E test knows the email, so it knows the file name.
        // No accumulation, no cross-test interference.
        var fileName = $"{email}.txt";
        var path = Path.Combine(directory, fileName);
        File.WriteAllText(path, confirmationUrl);

        // The folder only: the file is named by the address, and the link holds a token.
        IdentityLog.DevEmailWritten(logger, directory);

        return Task.CompletedTask;
    }
}

/// <summary>
/// Configuration for the development file-based email sender.
/// </summary>
public sealed class DevEmailOptions
{
    public const string SectionName = "DevEmail";

    /// <summary>Directory where one confirmation file per email is written.</summary>
    public string OutputPath { get; init; } = "dev-emails";
}
