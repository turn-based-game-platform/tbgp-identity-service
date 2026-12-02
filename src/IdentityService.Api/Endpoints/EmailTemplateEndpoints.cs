using System.Net;
using FluentValidation;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Platform.Shared.Kernel.Primitives;
using Resend;
using TurnBasedGame.IdentityService.Infrastructure.Auth;

namespace TurnBasedGame.IdentityService.Api.Endpoints;

/// <summary>
/// The owner's endpoints for managing Resend email templates. A thin passthrough over the
/// Resend SDK — Resend is the source of truth (no local persistence). Only the owner reaches them: a template is what
/// the platform sends in its own name — the confirmation email among them — so an admin who could change one could
/// stop the registrations or send a phishing text from the platform's address. A failed provider call becomes the platform
/// problem for what went wrong: an unknown template → 404, a call the provider refuses as
/// invalid (400 or 422 — about the admin's input, or a key it does not accept, which it also
/// answers with 400 here and names without the key) → 422 with the provider's reason, anything
/// else (a missing key, a rate limit, an outage) → 502 without the provider's own message.
/// </summary>
public static class EmailTemplateEndpoints
{
    /// <summary>The dependency name a 502 reports — never the provider's own message.</summary>
    private const string EmailProvider = "email-provider";

    /// <summary>
    /// The largest body a template's create or change takes, in bytes: an email's HTML with its styles inlined runs to
    /// tens of KB, past the platform's default for a request.
    /// </summary>
    public const long TemplateBodyBytes = 256 * 1024;

    private static readonly TemplateValidator Validator = new();

    public static IEndpointRouteBuilder MapEmailTemplateEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/admin/email-templates")
            .WithTags("Email Templates")
            .RequireAuthorization(IdentityPolicies.Owner)
            .WithMetadata(new RequestSizeLimitAttribute(TemplateBodyBytes));

        // Every call may meet the provider's refusal of the template (422) or its failure (502); one naming a template, a
        // template it does not know (404).
        group.MapGet("/", ListTemplates)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status502BadGateway);
        group.MapGet("/{id}", GetTemplate)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status502BadGateway);
        group.MapPost("/", CreateTemplate)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status502BadGateway);
        group.MapPatch("/{id}", UpdateTemplate)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status502BadGateway);
        group.MapDelete("/{id}", DeleteTemplate)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status502BadGateway);
        group.MapPost("/{id}/publish", PublishTemplate)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status502BadGateway);

        return app;
    }

    private static async Task<Ok<List<TemplateSummary>>> ListTemplates(IResend resend, CancellationToken ct)
    {
        var response = await resend.TemplateListAsync(cancellationToken: ct);
        return response.Success
            ? TypedResults.Ok(response.Content.Data)
            : throw ProviderFailure(response.Exception, templateId: null);
    }

    private static async Task<Ok<Template>> GetTemplate(string id, IResend resend, CancellationToken ct)
    {
        var response = await resend.TemplateRetrieveAsync(id, ct);
        return response.Success
            ? TypedResults.Ok(response.Content)
            : throw ProviderFailure(response.Exception, id);
    }

    private static async Task<Created<TemplateCreated>> CreateTemplate(
        TemplateData template, IResend resend, CancellationToken ct)
    {
        await Validator.ValidateAndThrowAsync(template, ct);
        var response = await resend.TemplateCreateAsync(template, ct);
        return response.Success
            ? TypedResults.Created($"/admin/email-templates/{response.Content}", new TemplateCreated(response.Content))
            : throw ProviderFailure(response.Exception, templateId: null);
    }

    private static async Task<NoContent> UpdateTemplate(
        string id, TemplateData template, IResend resend, CancellationToken ct)
    {
        await Validator.ValidateAndThrowAsync(template, ct);
        var response = await resend.TemplateUpdateAsync(id, template, ct);
        return response.Success
            ? TypedResults.NoContent()
            : throw ProviderFailure(response.Exception, id);
    }

    private static async Task<NoContent> DeleteTemplate(string id, IResend resend, CancellationToken ct)
    {
        var response = await resend.TemplateDeleteAsync(id, ct);
        return response.Success
            ? TypedResults.NoContent()
            : throw ProviderFailure(response.Exception, id);
    }

    private static async Task<NoContent> PublishTemplate(string id, IResend resend, CancellationToken ct)
    {
        var response = await resend.TemplatePublishAsync(id, ct);
        return response.Success
            ? TypedResults.NoContent()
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

    /// <summary>
    /// A template the routes pass on carries its variables — an empty list for none: the provider's SDK cannot leave the
    /// field out, the provider takes no null, and an empty list in an update would clear the template's variables.
    /// </summary>
    private sealed class TemplateValidator : AbstractValidator<TemplateData>
    {
        public TemplateValidator() => RuleFor(template => template.Variables).NotNull();
    }

    /// <summary>Error codes of the email-template endpoints.</summary>
    private static class EmailTemplateErrors
    {
        public const string NotFound = "EmailTemplate.NotFound";
        public const string Rejected = "EmailTemplate.Rejected";
    }
}

/// <summary>A template the provider made, by the id it gave it.</summary>
public sealed record TemplateCreated(Guid Id);
