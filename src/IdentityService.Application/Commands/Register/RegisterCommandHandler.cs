using MediatR;
using Platform.Shared.Kernel.Primitives;
using TurnBasedGame.IdentityService.Application.Abstractions;
using TurnBasedGame.IdentityService.Domain.Entities;
using TurnBasedGame.IdentityService.Domain.Repositories;

namespace TurnBasedGame.IdentityService.Application.Commands.Register;

public sealed class RegisterCommandHandler(
    IAccountService accountService,
    IPlayerProfileRepository profileRepository,
    IEmailSender emailSender)
    : IRequestHandler<RegisterCommand, Result<Guid>>
{
    public async Task<Result<Guid>> Handle(RegisterCommand cmd, CancellationToken ct)
    {
        var accountResult = await accountService.RegisterAsync(cmd.Email, cmd.Password, ct);
        if (accountResult.IsFailure)
        {
            return Result<Guid>.Failure(accountResult.Errors);
        }

        var userId = accountResult.Value;
        var profile = PlayerProfile.Create(userId, cmd.DisplayName);
        await profileRepository.AddAsync(profile, ct);

        var tokenResult = await accountService.GenerateEmailConfirmationTokenAsync(userId, ct);
        if (tokenResult.IsSuccess)
        {
            await emailSender.SendConfirmationAsync(cmd.Email, tokenResult.Value, ct);
        }

        return Result<Guid>.Success(userId);
    }
}