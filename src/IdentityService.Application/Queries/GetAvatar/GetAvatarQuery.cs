using MediatR;
using Platform.Shared.Storage;

namespace TurnBasedGame.IdentityService.Application.Queries.GetAvatar;

/// <summary>One size of a player's avatar, as any signed-in player sees it (the player as <c>/players/{id}</c> shows them).</summary>
public sealed record GetAvatarQuery(Guid PlayerId, int Size) : IRequest<Avatar?>;

/// <summary>
/// An avatar's image, opened from the object storage, and its current version; null when the player is not seen or has
/// no avatar. Disposing it closes the connection to the storage.
/// </summary>
public sealed record Avatar(StoredObject Image, string Version) : IDisposable
{
    public void Dispose() => Image.Dispose();
}
