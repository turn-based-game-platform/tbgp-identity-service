using Microsoft.AspNetCore.Mvc;
using Resend;

namespace TurnBasedGame.IdentityService.Api.Endpoints;

/// <summary>
/// Admin endpoints for managing Resend email templates. A thin passthrough over the
/// Resend SDK — Resend is the source of truth (no local persistence). All endpoints
/// require the <c>platform.admin</c> scope.
/// </summary>
public static class EmailTemplateEndpoints
{
    public static IEndpointRouteBuilder MapEmailTemplateEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/admin/email-templates")
            .WithTags("Email Templates")
            .RequireAuthorization("platform.admin");

        group.MapGet("/", ListTemplates);
        group.MapGet("/{id}", GetTemplate);
        group.MapPost("/", CreateTemplate);
        group.MapPatch("/{id}", UpdateTemplate);
        group.MapDelete("/{id}", DeleteTemplate);
        group.MapPost("/{id}/publish", PublishTemplate);

        return app;
    }

    private static async Task<IResult> ListTemplates(IResend resend, CancellationToken ct)
    {
        var response = await resend.TemplateListAsync(cancellationToken: ct);
        return response.Success
            ? Results.Ok(response.Content.Data)
            : Results.BadRequest(new { error = response.Exception?.Message });
    }

    private static async Task<IResult> GetTemplate(string id, IResend resend, CancellationToken ct)
    {
        var response = await resend.TemplateRetrieveAsync(id, ct);
        return response.Success
            ? Results.Ok(response.Content)
            : Results.NotFound(new { error = response.Exception?.Message });
    }

    private static async Task<IResult> CreateTemplate(
        TemplateData template, IResend resend, CancellationToken ct)
    {
        var response = await resend.TemplateCreateAsync(template, ct);
        return response.Success
            ? Results.Created($"/admin/email-templates/{response.Content}", new { id = response.Content })
            : Results.BadRequest(new { error = response.Exception?.Message });
    }

    private static async Task<IResult> UpdateTemplate(
        string id, TemplateData template, IResend resend, CancellationToken ct)
    {
        var response = await resend.TemplateUpdateAsync(id, template, ct);
        return response.Success
            ? Results.Ok()
            : Results.BadRequest(new { error = response.Exception?.Message });
    }

    private static async Task<IResult> DeleteTemplate(string id, IResend resend, CancellationToken ct)
    {
        var response = await resend.TemplateDeleteAsync(id, ct);
        return response.Success
            ? Results.NoContent()
            : Results.BadRequest(new { error = response.Exception?.Message });
    }

    private static async Task<IResult> PublishTemplate(string id, IResend resend, CancellationToken ct)
    {
        var response = await resend.TemplatePublishAsync(id, ct);
        return response.Success
            ? Results.Ok()
            : Results.BadRequest(new { error = response.Exception?.Message });
    }
}
