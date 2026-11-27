using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Platform.Shared.Infrastructure.Persistence;
using TurnBasedGame.IdentityService.Domain.Entities;
using TurnBasedGame.IdentityService.Domain.Repositories;
using TurnBasedGame.IdentityService.Infrastructure.Data;

namespace TurnBasedGame.IdentityService.Infrastructure.Repositories;

/// <summary>
/// The player lists' queries, each served by an index — built here so that the repository runs
/// them and the list test checks the very same SQL.
/// </summary>
public static class PlayerProfileLists
{
    /// <summary>The registry's orders, mapped to the profile's members (a nickname orders whatever its case).</summary>
    public static readonly ListSpec<PlayerProfile> Admin = new ListSpec<PlayerProfile>(PlayerLists.AdminSorts, p => p.Id)
        .SortBy(PlayerLists.RegisteredAt, p => p.RegisteredAtUtc)
        .SortBy(PlayerLists.Nickname, p => p.NormalizedNickname);

    /// <summary>The player picker's order, mapped to the profile's member (a nickname orders whatever its case).</summary>
    public static readonly ListSpec<PlayerProfile> Picker = new ListSpec<PlayerProfile>(PlayerLists.PickerSorts, p => p.Id)
        .SortBy(PlayerLists.Nickname, p => p.NormalizedNickname);

    private const string LikeEscape = "\\";

    /// <summary>
    /// The accounts' registry, deactivated ones included. A search matches the nickname, the display name or the
    /// account's e-mail: the ids of three queries joined by <c>UNION</c>, so each is served by its own trigram index (an
    /// <c>OR</c> across the columns and the two tables leaves the planner nothing but a scan).
    /// </summary>
    public static IQueryable<PlayerProfile> AccountRegistry(IdentityDbContext context, string? search, PlayerStatus? status)
    {
        var all = context.PlayerProfiles.IgnoreQueryFilters().AsNoTracking();
        var profiles = all;
        if (!string.IsNullOrEmpty(search))
        {
            var pattern = Containing(search);
            var accountsByEmail = context.Users
                .Where(u => EF.Functions.ILike(u.NormalizedEmail!, pattern, LikeEscape))
                .Select(u => u.Id);
            var matching = Matching(all, pattern)
                .Union(all.Where(p => accountsByEmail.Contains(p.Id)).Select(p => p.Id));
            profiles = all.Where(p => matching.Contains(p.Id));
        }

        // The same rule as PlayerProfile.Status, in a form the database can filter by.
        return status switch
        {
            PlayerStatus.Active => profiles.Where(p => !p.IsDeleted && !p.IsBanned && p.IsActivated),
            PlayerStatus.Pending => profiles.Where(p => !p.IsDeleted && !p.IsBanned && !p.IsActivated),
            PlayerStatus.Banned => profiles.Where(p => !p.IsDeleted && p.IsBanned),
            PlayerStatus.Deactivated => profiles.Where(p => p.IsDeleted),
            _ => profiles
        };
    }

    /// <summary>
    /// The profiles players may see — where every read a player makes starts (the registry does not). For players an
    /// account that is not activated — its e-mail not confirmed — does not exist: it never signed in, and anyone can make
    /// one under any name. The soft-delete query filter hides the deactivated. Both are conditions on the profile's own
    /// row, so the picker's partial indexes hold only the rows it shows.
    /// </summary>
    public static IQueryable<PlayerProfile> Public(IdentityDbContext context)
        => context.PlayerProfiles.AsNoTracking().Where(p => p.IsActivated);

    /// <summary>
    /// The player picker — a feed of players to find and invite: the players others may see (<see cref="Public"/>) who
    /// are not banned, whose nickname or display name contains <paramref name="search"/> — served by the picker's partial
    /// indexes (<see cref="Data.Configurations.PlayerProfileConfiguration.PickerIndex"/> and its two trigram ones).
    /// </summary>
    public static IQueryable<PlayerProfile> PickerFeed(IdentityDbContext context, string? search)
    {
        var players = Public(context).Where(p => !p.IsBanned);
        if (string.IsNullOrEmpty(search))
        {
            return players;
        }

        var matching = Matching(players, Containing(search));
        return players.Where(p => matching.Contains(p.Id));
    }

    /// <summary>
    /// The ids of the profiles whose nickname or display name matches <paramref name="pattern"/> — two queries joined by
    /// <c>UNION</c>, each served by its own trigram index.
    /// </summary>
    private static IQueryable<Guid> Matching(IQueryable<PlayerProfile> profiles, string pattern) =>
        profiles.Where(p => EF.Functions.ILike(p.Nickname, pattern, LikeEscape)).Select(p => p.Id)
            .Union(profiles.Where(p => EF.Functions.ILike(p.DisplayName!, pattern, LikeEscape)).Select(p => p.Id));

    /// <summary>A <c>LIKE</c> pattern for "contains <paramref name="text"/>", its wildcards taken literally.</summary>
    private static string Containing(string text) => $"%{Regex.Replace(text, @"[\\%_]", @"\$0")}%";
}
