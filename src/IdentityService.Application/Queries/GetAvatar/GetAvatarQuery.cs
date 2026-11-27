using MediatR;
using Platform.Shared.Kernel.Primitives;
using Platform.Shared.Storage;

namespace TurnBasedGame.IdentityService.Application.Queries.GetAvatar;

/// <summary>
/// One size of a player's avatar, as any signed-in player sees it (the player as <c>/players/{id}</c> shows them); a
/// player with no avatar, or one players do not see, is the same <c>Avatar.NotFound</c>.
/// </summary>
public sealed record GetAvatarQuery(Guid PlayerId, int Size) : IRequest<Result<Avatar>>;

/// <summary>
/// An avatar's image, opened from the object storage, and its current version. Disposing it closes the connection to the
/// storage.
/// </summary>
public sealed record Avatar(StoredObject Image, string Version) : IDisposable
{
    public void Dispose() => Image.Dispose();
}
