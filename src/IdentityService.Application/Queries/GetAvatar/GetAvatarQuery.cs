using MediatR;
using Platform.Shared.Kernel.Primitives;
using Platform.Shared.Storage;

namespace TurnBasedGame.IdentityService.Application.Queries.GetAvatar;

/// <summary>
/// One size of a player's avatar, as any signed-in player sees it (the player as <c>/players/{id}</c> shows them); a
/// player with no avatar, or one players do not see, is the same <c>Avatar.NotFound</c>. <paramref name="HeldVersions"/>
/// are the versions the client holds already: holding the current one, it is told so, and the storage is not read.
/// </summary>
public sealed record GetAvatarQuery(Guid PlayerId, int Size, IReadOnlyCollection<string> HeldVersions) : IRequest<Result<Avatar>>;

/// <summary>
/// An avatar's current version and its image, opened from the object storage — none when the client holds that version.
/// Disposing it closes the connection to the storage.
/// </summary>
public sealed record Avatar(string Version, StoredObject? Image) : IDisposable
{
    public void Dispose() => Image?.Dispose();
}
