using System.ComponentModel.DataAnnotations;
using TurnBasedGame.IdentityService.Domain.Entities;

namespace TurnBasedGame.IdentityService.Api.Endpoints;

// The bodies of the players' and the accounts' routes. Their attributes state each field's rule in the API document, from
// the constants the validators use, so a client checks a field as the service does; the validators stay the check — the
// attributes check nothing. A file apart from their endpoints: there the annotations' names would clash with
// FluentValidation's (`ValidationException`).

/// <summary>A player's new nickname.</summary>
public sealed record UpdateNicknameRequest(
    [property: StringLength(Nicknames.MaxLength, MinimumLength = Nicknames.MinLength)]
    [property: RegularExpression(Nicknames.PortablePattern)]
    string Nickname);

/// <summary>A player's display name, or none (a blank one too) to clear it; its length counts once it is trimmed.</summary>
public sealed record UpdateDisplayNameRequest(
    [property: StringLength(DisplayNames.MaxLength)]
    string? DisplayName);

/// <summary>An admin's reason for a ban.</summary>
public sealed record BanPlayerRequest(
    [property: StringLength(PlayerProfile.MaxBanReasonLength, MinimumLength = 1)]
    string Reason);
