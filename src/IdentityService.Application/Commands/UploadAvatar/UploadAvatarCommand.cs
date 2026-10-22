using MediatR;
using Platform.Shared.Kernel.Abstractions;

namespace TurnBasedGame.IdentityService.Application.Commands.UploadAvatar;

public sealed record UploadAvatarCommand(Guid PlayerId, Stream Content, string ContentType, string FileName)
    : IRequest<string>, ICommand<string>;
