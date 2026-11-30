using MediatR;
using Platform.Shared.Kernel.Abstractions;
using Platform.Shared.Kernel.Primitives;

namespace TurnBasedGame.IdentityService.Application.Commands.UpdateNickname;

/// <summary>Changes the caller's own nickname; their own in another case is theirs to take.</summary>
public sealed record UpdateNicknameCommand(Guid PlayerId, string Nickname)
    : IRequest<Result>, ICommand<Result>;
