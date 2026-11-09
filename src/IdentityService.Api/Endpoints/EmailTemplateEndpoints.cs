using System.Net;
using Microsoft.AspNetCore.Mvc;
using Platform.Shared.Kernel.Primitives;
using Platform.Shared.Security;
using Resend;

namespace TurnBasedGame.IdentityService.Api.Endpoints;

/// <summary>
/// Admin endpoints for managing Resend email templates. A thin passthrough over the
/// Resend SDK — Resend is the source of truth (no local persistence). All endpoints
/// require the <c>platform.admin</c> scope. A failed provider call becomes the platform
/// problem for what went wrong: an unknown template → 404, a template the provider rejects →
/// 422 with the provider's reason, anything else (credentials, rate limit, outage) → 502
/// without the provider's own message.
/// </summary>
public static class EmailTemplateEndpoints
{
    /// <summary>The dependency name a 502 reports — never the provider's own message.</summary>
    private const string EmailProvider = "email-provider";

    public static IEndpointRouteBuilder MapEmailTemplateEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/admin/email-templates")
            .WithTags("Email Templates")
            .RequireAuthorization(PlatformPolicies.Admin);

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
            : throw ProviderFailure(response.Exception, templateId: null);
    }

    private static async Task<IResult> GetTemplate(string id, IResend resend, CancellationToken ct)
    {
        var response = await resend.TemplateRetrieveAsync(id, ct);
        return response.Success
            ? Results.Ok(response.Content)
            : throw ProviderFailure(response.Exception, id);
    }

    private static async Task<IResult> CreateTemplate(
        TemplateData template, IResend resend, CancellationToken ct)
    {
        var response = await resend.TemplateCreateAsync(template, ct);
        return response.Success
            ? Results.Created($"/admin/email-templates/{response.Content}", new { id = response.Content })
            : throw ProviderFailure(response.Exception, templateId: null);
    }

    private static async Task<IResult> UpdateTemplate(
        string id, TemplateData template, IResend resend, CancellationToken ct)
    {
        var response = await resend.TemplateUpdateAsync(id, template, ct);
        return response.Success
            ? Results.Ok()
            : throw ProviderFailure(response.Exception, id);
    }

    private static async Task<IResult> DeleteTemplate(string id, IResend resend, CancellationToken ct)
    {
        var response = await resend.TemplateDeleteAsync(id, ct);
        return response.Success
            ? Results.NoContent()
            : throw ProviderFailure(response.Exception, id);
    }

    private static async Task<IResult> PublishTemplate(string id, IResend resend, CancellationToken ct)
    {
        var response = await resend.TemplatePublishAsync(id, ct);
        return response.Success
            ? Results.Ok()
            : throw ProviderFailure(response.Exception, id);
    }

    /// <summary>
    /// What a failed provider call means for the caller. Only a rejection of the template itself carries the
    /// provider's text (it is about the admin's own input); every other failure is a 502 naming the dependency.
    /// </summary>
    private static Exception ProviderFailure(ResendException? error, string? templateId)
    {
        if (error is null)
        {
            return new UpstreamException(EmailProvider, "Email template call failed without an error from the provider.");
        }

        return error.StatusCode switch
        {
            HttpStatusCode.NotFound when templateId is not null => new DomainException(
                EmailTemplateErrors.NotFound,
                "Email template not found.",
                new Dictionary<string, object> { ["templateId"] = templateId },
                DomainErrorKind.NotFound),
            HttpStatusCode.BadRequest or HttpStatusCode.UnprocessableEntity => new DomainException(
                EmailTemplateErrors.Rejected,
                "The email provider rejected the template.",
                new Dictionary<string, object> { ["reason"] = error.Message },
                DomainErrorKind.Validation),
            _ => new UpstreamException(EmailProvider, $"Email template call failed: {error.Message}", error)
        };
    }

    /// <summary>Error codes of the email-template endpoints.</summary>
    private static class EmailTemplateErrors
    {
        public const string NotFound = "EmailTemplate.NotFound";
        public const string Rejected = "EmailTemplate.Rejected";
    }
}
