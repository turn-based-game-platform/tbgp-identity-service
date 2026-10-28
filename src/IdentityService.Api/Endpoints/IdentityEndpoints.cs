using FluentValidation;
using FluentValidation.Results;
using FluentValidation.Validators;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using Platform.Shared.Web;
using Platform.Shared.Security;
using TurnBasedGame.IdentityService.Application.Commands.BanPlayer;
using TurnBasedGame.IdentityService.Application.Commands.ConfirmEmail;
using TurnBasedGame.IdentityService.Application.Commands.DeactivateAccount;
using TurnBasedGame.IdentityService.Application.Commands.DeactivatePlayer;
using TurnBasedGame.IdentityService.Application.Commands.ReactivatePlayer;
using TurnBasedGame.IdentityService.Application.Commands.Register;
using TurnBasedGame.IdentityService.Application.Commands.UnbanPlayer;
using TurnBasedGame.IdentityService.Application.Commands.UpdateDisplayName;
using TurnBasedGame.IdentityService.Application.Commands.UploadAvatar;
using TurnBasedGame.IdentityService.Application.Dto;
using TurnBasedGame.IdentityService.Application.Queries.GetAdminPlayers;
using TurnBasedGame.IdentityService.Application.Queries.GetMyProfile;
using TurnBasedGame.IdentityService.Application.Queries.GetPlayerById;
using TurnBasedGame.IdentityService.Application.Queries.GetPlayersByIds;

namespace TurnBasedGame.IdentityService.Api.Endpoints;

public static class IdentityEndpoints
{
    public static IEndpointRouteBuilder MapIdentityEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/register", Register).AllowAnonymous();
        app.MapPost("/confirm-email", ConfirmEmail).AllowAnonymous();

        var group = app.MapGroup("/players").WithTags("Players");

        group.MapGet("/me", GetMyProfile).RequireAuthorization();
        group.MapGet("/{id:guid}", GetPlayerById).RequireAuthorization();
        group.MapGet("/by-ids", GetPlayersByIds).RequireAuthorization();
        group.MapPut("/me/avatar", UploadAvatar).RequireAuthorization();
        group.MapPut("/me/display-name", UpdateDisplayName).RequireAuthorization();
        group.MapDelete("/me", DeactivateAccount).RequireAuthorization();

        // Deactivation is dual-access (a player deactivates their own account via DELETE
        // /players/me above; an admin deactivates any player here), so it stays under /players.
        group.MapPost("/{id:guid}/deactivate", DeactivatePlayer).RequireAuthorization("platform.admin");

        // Admin-only actions live under /admin/players: the User BFF only proxies /api/players/**
        // (it has no /api/admin/** route), so these are physically unreachable through it — only
        // the Admin BFF reaches /admin/**. The platform.admin scope is enforced regardless.
        app.MapPost("/admin/players/{id:guid}/ban", BanPlayer).RequireAuthorization("platform.admin");
        app.MapPost("/admin/players/{id:guid}/unban", UnbanPlayer).RequireAuthorization("platform.admin");
        app.MapPost("/admin/players/{id:guid}/reactivate", ReactivatePlayer).RequireAuthorization("platform.admin");

        app.MapGet("/admin/players", GetAdminPlayers).RequireAuthorization("platform.admin");

        return app;
    }

    private static async Task<IResult> Register(
        RegisterRequest request, IMediator mediator, HttpContext http, CancellationToken ct)
    {
        var result = await mediator.Send(
            new RegisterCommand(request.Email, request.Password, request.DisplayName), ct);

        return result.IsSuccess
            ? Results.Ok(new { userId = result.Value })
            : result.ToProblem(http);
    }

    private static async Task<IResult> ConfirmEmail(
        ConfirmEmailRequest request, IMediator mediator, HttpContext http, CancellationToken ct)
    {
        var result = await mediator.Send(
            new ConfirmEmailCommand(request.UserId, request.Token), ct);

        return result.IsSuccess
            ? Results.Ok()
            : result.ToProblem(http);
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
        var cmd = new UploadAvatarCommand(userId, stream, file.ContentType, file.FileName);
        var objectKey = await mediator.Send(cmd, ct);
        return Results.Ok(new { avatarObjectKey = objectKey });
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
        [FromQuery] int page, [FromQuery] int pageSize, IMediator mediator, CancellationToken ct)
    {
        var (items, totalCount) = await mediator.Send(new GetAdminPlayersQuery(page, pageSize), ct);
        return Results.Ok(PageResult<PlayerProfileDto>.Create(items, totalCount, page, pageSize));
    }
}

public sealed record UpdateDisplayNameRequest(string DisplayName);
public sealed record BanPlayerRequest(string Reason);
public sealed record RegisterRequest(string Email, string Password, string DisplayName);
public sealed record ConfirmEmailRequest(Guid UserId, string Token);
