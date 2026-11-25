using FluentValidation;
using FluentValidation.Results;
using FluentValidation.Validators;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;
using Platform.Shared.Kernel.Paging;
using Platform.Shared.Web;
using Platform.Shared.Security;
using TurnBasedGame.IdentityService.Application.Avatars;
using TurnBasedGame.IdentityService.Application.Commands.BanPlayer;
using TurnBasedGame.IdentityService.Application.Commands.DeactivateAccount;
using TurnBasedGame.IdentityService.Application.Commands.DeactivatePlayer;
using TurnBasedGame.IdentityService.Application.Commands.ReactivatePlayer;
using TurnBasedGame.IdentityService.Application.Commands.SetAdminRole;
using TurnBasedGame.IdentityService.Application.Commands.UnbanPlayer;
using TurnBasedGame.IdentityService.Application.Commands.UpdateDisplayName;
using TurnBasedGame.IdentityService.Application.Commands.UploadAvatar;
using TurnBasedGame.IdentityService.Application.Dto;
using TurnBasedGame.IdentityService.Application.Queries.GetAdminPlayers;
using TurnBasedGame.IdentityService.Application.Queries.GetAvatar;
using TurnBasedGame.IdentityService.Application.Queries.GetMyProfile;
using TurnBasedGame.IdentityService.Application.Queries.GetPlayerById;
using TurnBasedGame.IdentityService.Application.Queries.GetPlayers;
using TurnBasedGame.IdentityService.Application.Queries.GetPlayersByIds;
using TurnBasedGame.IdentityService.Domain.Entities;
using TurnBasedGame.IdentityService.Infrastructure.Auth;

namespace TurnBasedGame.IdentityService.Api.Endpoints;

public static class IdentityEndpoints
{
    /// <summary>
    /// The largest body an avatar upload takes, in bytes: the largest picture and room for the form around it (its
    /// boundaries and part headers). Past it the upload is a 413 as it is read, before the form is buffered.
    /// </summary>
    public const long AvatarUploadBytes = AvatarSizes.MaxSourceBytes + (16 * 1024);

    public static IEndpointRouteBuilder MapIdentityEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/players").WithTags("Players");

        group.MapGet("", GetPlayers).RequireAuthorization();
        group.MapGet("/me", GetMyProfile).RequireAuthorization();
        group.MapGet("/{id:guid}", GetPlayerById).RequireAuthorization();
        group.MapGet("/by-ids", GetPlayersByIds).RequireAuthorization();
        group.MapPut("/me/avatar", UploadAvatar).RequireAuthorization()
            .WithMetadata(new RequestSizeLimitAttribute(AvatarUploadBytes));
        group.MapGet("/{id:guid}/avatar", GetAvatar).RequireAuthorization();
        group.MapPut("/me/display-name", UpdateDisplayName).RequireAuthorization();
        group.MapDelete("/me", DeactivateAccount).RequireAuthorization();

        // Deactivation is dual-access (a player deactivates their own account via DELETE
        // /players/me above; an admin deactivates any player here), so it stays under /players.
        group.MapPost("/{id:guid}/deactivate", DeactivatePlayer).RequireAuthorization(PlatformPolicies.Admin);

        // Admin-only actions live under /admin/players: the User BFF only proxies /api/players/**
        // (it has no /api/admin/** route), so these are physically unreachable through it — only
        // the Admin BFF reaches /admin/**. The platform.admin scope is enforced regardless.
        app.MapPost("/admin/players/{id:guid}/ban", BanPlayer).RequireAuthorization(PlatformPolicies.Admin);
        app.MapPost("/admin/players/{id:guid}/unban", UnbanPlayer).RequireAuthorization(PlatformPolicies.Admin);
        app.MapPost("/admin/players/{id:guid}/reactivate", ReactivatePlayer).RequireAuthorization(PlatformPolicies.Admin);

        app.MapGet("/admin/players", GetAdminPlayers).RequireAuthorization(PlatformPolicies.Admin);

        // The owner's actions — managing the admins: the owner only, the role read from this service's own
        // account store on every call. Reached through the Admin BFF, like the other admin actions.
        app.MapPost("/admin/players/{id:guid}/grant-admin", GrantAdmin).RequireAuthorization(IdentityPolicies.Owner);
        app.MapPost("/admin/players/{id:guid}/revoke-admin", RevokeAdmin).RequireAuthorization(IdentityPolicies.Owner);

        return app;
    }

    private static async Task<IResult> GrantAdmin(Guid id, IMediator mediator, HttpContext http, CancellationToken ct)
    {
        var result = await mediator.Send(new SetAdminRoleCommand(id, IsAdmin: true), ct);
        return result.IsSuccess ? Results.Ok() : result.ToProblem(http);
    }

    private static async Task<IResult> RevokeAdmin(Guid id, IMediator mediator, HttpContext http, CancellationToken ct)
    {
        var result = await mediator.Send(new SetAdminRoleCommand(id, IsAdmin: false), ct);
        return result.IsSuccess ? Results.Ok() : result.ToProblem(http);
    }

    private static async Task<IResult> GetMyProfile(
        IMediator mediator, IUserContext userContext, CancellationToken ct)
    {
        if (!Guid.TryParse(userContext.UserId, out var userId))
        {
            return Results.Unauthorized();
        }

        var result = await mediator.Send(new GetMyProfileQuery(userId), ct);
        return result is null ? Results.NotFound() : Results.Ok(result);
    }

    private static async Task<IResult> GetPlayerById(
        Guid id, IMediator mediator, CancellationToken ct)
    {
        var result = await mediator.Send(new GetPlayerByIdQuery(id), ct);
        return result is null ? Results.NotFound() : Results.Ok(result);
    }

    private static async Task<IResult> GetPlayersByIds(
        [FromQuery] Guid[] userIds, IMediator mediator, CancellationToken ct)
    {
        var result = await mediator.Send(new GetPlayersByIdsQuery(userIds), ct);
        return Results.Ok(result);
    }

    // The player picker: a cursor feed of players to find and invite (banned and deactivated excluded).
    private static async Task<IResult> GetPlayers(
        IMediator mediator, CancellationToken ct,
        [FromQuery] string? q = null, [FromQuery] string? sort = null,
        [FromQuery] int limit = ListLimits.DefaultLimit, [FromQuery] string? before = null, [FromQuery] string? after = null)
    {
        var page = await mediator.Send(new GetPlayersQuery(new CursorPageRequest(limit, before, after, sort), q), ct);
        return Results.Ok(page);
    }

    private static async Task<IResult> UploadAvatar(
        HttpRequest request, IMediator mediator, IUserContext userContext, CancellationToken ct)
    {
        if (!Guid.TryParse(userContext.UserId, out var userId))
        {
            return Results.Unauthorized();
        }

        // Reading a form from a request that is not one throws InvalidOperationException (a 500); answer it as
        // the client mistake it is — 415, through the same path as any request the framework cannot bind.
        if (!request.HasFormContentType)
        {
            throw new BadHttpRequestException("The avatar must be sent as multipart/form-data.", StatusCodes.Status415UnsupportedMediaType);
        }

        var form = await request.ReadFormAsync(ct);
        var file = form.Files.GetFile(UploadAvatarCommand.FileField);
        if (file is null)
        {
            // A missing file fails like any other invalid field: the platform validation error (400), under
            // the field the form uses, in the same shape the command validator reports type and size.
            throw new ValidationException(
            [
                new ValidationFailure(UploadAvatarCommand.FileField, "File is required.")
                {
                    ErrorCode = nameof(NotEmptyValidator<object, object>)
                }
            ]);
        }

        await using var stream = file.OpenReadStream();
        return Results.Ok(await mediator.Send(new UploadAvatarCommand(userId, stream), ct));
    }

    // One size of a player's avatar. Asked with its current version (`v`, from the profile), the answer never changes,
    // and a browser keeps it for good; asked without it or with an old one, it is the current image, checked each time.
    private static async Task<IResult> GetAvatar(
        Guid id, IMediator mediator, HttpContext http, CancellationToken ct,
        [FromQuery] int size = 128, [FromQuery] string? v = null)
    {
        var avatar = await mediator.Send(new GetAvatarQuery(id, size), ct);
        if (avatar is null)
        {
            return Results.NotFound();
        }

        http.Response.RegisterForDispose(avatar);
        http.Response.Headers.CacheControl = v == avatar.Version
            ? "private, max-age=31536000, immutable"
            : "private, no-cache";
        http.Response.Headers.XContentTypeOptions = "nosniff";
        return Results.Stream(
            avatar.Image.Content, avatar.Image.ContentType, entityTag: new EntityTagHeaderValue(avatar.Image.ETag));
    }

    private static async Task<IResult> UpdateDisplayName(
        UpdateDisplayNameRequest request, IMediator mediator, IUserContext userContext, HttpContext http, CancellationToken ct)
    {
        if (!Guid.TryParse(userContext.UserId, out var userId))
        {
            return Results.Unauthorized();
        }

        var cmd = new UpdateDisplayNameCommand(userId, request.DisplayName);
        var result = await mediator.Send(cmd, ct);
        return result.IsSuccess ? Results.Ok() : result.ToProblem(http);
    }

    private static async Task<IResult> DeactivateAccount(
        IMediator mediator, IUserContext userContext, HttpContext http, CancellationToken ct)
    {
        if (!Guid.TryParse(userContext.UserId, out var userId))
        {
            return Results.Unauthorized();
        }

        var result = await mediator.Send(new DeactivateAccountCommand(userId), ct);
        return result.IsSuccess ? Results.NoContent() : result.ToProblem(http);
    }

    private static async Task<IResult> DeactivatePlayer(
        Guid id, IMediator mediator, HttpContext http, CancellationToken ct)
    {
        var result = await mediator.Send(new DeactivatePlayerCommand(id), ct);
        return result.IsSuccess ? Results.Ok() : result.ToProblem(http);
    }

    private static async Task<IResult> ReactivatePlayer(
        Guid id, IMediator mediator, HttpContext http, CancellationToken ct)
    {
        var result = await mediator.Send(new ReactivatePlayerCommand(id), ct);
        return result.IsSuccess ? Results.Ok() : result.ToProblem(http);
    }

    private static async Task<IResult> BanPlayer(
        Guid id, BanPlayerRequest request, IMediator mediator, IUserContext userContext, HttpContext http, CancellationToken ct)
    {
        if (!Guid.TryParse(userContext.UserId, out var adminId))
        {
            return Results.Unauthorized();
        }

        var cmd = new BanPlayerCommand(id, adminId, request.Reason);
        var result = await mediator.Send(cmd, ct);
        return result.IsSuccess ? Results.Ok() : result.ToProblem(http);
    }

    private static async Task<IResult> UnbanPlayer(
        Guid id, IMediator mediator, HttpContext http, CancellationToken ct)
    {
        var result = await mediator.Send(new UnbanPlayerCommand(id), ct);
        return result.IsSuccess ? Results.Ok() : result.ToProblem(http);
    }

    private static async Task<IResult> GetAdminPlayers(
        IMediator mediator, CancellationToken ct,
        [FromQuery] string? q = null, [FromQuery] EnumName<PlayerStatus>? status = null, [FromQuery] string? sort = null,
        [FromQuery] int page = 1, [FromQuery] int pageSize = ListLimits.DefaultPageSize)
    {
        var result = await mediator.Send(new GetAdminPlayersQuery(new OffsetPageRequest(page, pageSize, sort), q, status?.Value), ct);
        return Results.Ok(PageResult<AdminPlayerDto>.Create(result.Items, result.TotalItems, page, pageSize));
    }
}

public sealed record UpdateDisplayNameRequest(string DisplayName);
public sealed record BanPlayerRequest(string Reason);
