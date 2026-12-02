using FluentValidation;
using MediatR;
using TurnBasedGame.IdentityService.Application.Commands.RecoverAccount;

namespace TurnBasedGame.IdentityService.Api.Operator;

/// <summary>
/// The operator's command that gives an account back to a person who lost both its mailbox and its password — the owner to
/// themself, or to a player whose identity the owner checked apart from the platform. Run on the server, in the service's
/// container, against its database: <c>--recover-account &lt;account id&gt;</c>. The new address is asked on the console,
/// twice — never taken from the command line, which a shell keeps in its history — and is not printed back. Exit codes:
/// 0 done, 1 refused (nothing changed), 2 run wrong.
/// </summary>
public static class RecoverAccountCommandLine
{
    public const string Flag = "--recover-account";

    /// <summary>Whether <paramref name="args"/> ask for the command instead of starting the service.</summary>
    public static bool IsAsked(string[] args) => args.Contains(Flag, StringComparer.Ordinal);

    public static async Task<int> RunAsync(string[] args, IServiceProvider services, TextReader input, TextWriter output)
    {
        var at = Array.IndexOf(args, Flag);
        if (at + 1 >= args.Length || !Guid.TryParse(args[at + 1], out var accountId) || accountId == Guid.Empty)
        {
            await output.WriteLineAsync($"Run it as: {Flag} <account id>");
            return 2;
        }

        await output.WriteAsync("The account's new e-mail address: ");
        var email = (await input.ReadLineAsync())?.Trim() ?? string.Empty;
        await output.WriteAsync("The same address again: ");
        if (!string.Equals(email, (await input.ReadLineAsync())?.Trim(), StringComparison.Ordinal))
        {
            await output.WriteLineAsync("The two addresses differ: nothing changed.");
            return 1;
        }

        using var scope = services.CreateScope();
        var command = new RecoverAccountCommand(accountId, email);
        var validation = await scope.ServiceProvider.GetRequiredService<IValidator<RecoverAccountCommand>>().ValidateAsync(command);
        if (!validation.IsValid)
        {
            await output.WriteLineAsync($"Nothing changed: {string.Join(' ', validation.Errors.Select(e => e.ErrorMessage))}");
            return 1;
        }

        var result = await scope.ServiceProvider.GetRequiredService<IMediator>().Send(command);
        if (result.IsFailure)
        {
            await output.WriteLineAsync($"Nothing changed: {string.Join(' ', result.Errors.Select(e => e.Message))}");
            return 1;
        }

        await output.WriteLineAsync(
            "Done: the account signs in with the new address; every sign-in and passkey of it is gone, and a link setting a new password went to the address.");
        return 0;
    }
}
