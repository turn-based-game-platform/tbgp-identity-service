namespace TurnBasedGame.IdentityService.Application.Avatars;

/// <summary>
/// The object storage this service owns: its one bucket, named after the service and created at start, holding the
/// avatars under <see cref="AvatarSizes.Folder"/>.
/// </summary>
public static class IdentityStorage
{
    public const string Bucket = "identity-service";
}
