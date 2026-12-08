using System.Net;
using FluentValidation;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Platform.Shared.Kernel.Primitives;
using Platform.Shared.Web;
using Resend;
using TurnBasedGame.IdentityService.Infrastructure.Auth;

namespace TurnBasedGame.IdentityService.Api.Endpoints;

/// <summary>
/// The owner's endpoints for the email provider's templates — the provider is their only store (no local persistence).
/// The routes speak the service's own records: each call carries them over into the provider's SDK types and its answer
/// back, so the service's contract never follows the SDK's. Only the owner reaches them: a template is what the platform
/// sends in its own name — the confirmation email among them — so an admin who could change one could stop the
/// registrations or send a phishing text from the platform's address. A failed provider call becomes the platform
/// problem for what went wrong: an unknown template → 404, a call the provider refuses as invalid (400 or 422 — about the
/// admin's input, or a key it does not accept, which it also answers with 400 here and names without the key) → 422 with
/// the provider's reason, anything else (a missing key, a rate limit, an outage) → 502 without the provider's own message.
/// </summary>
public static class EmailTemplateEndpoints
{
    /// <summary>The tag of the email templates in the API document.</summary>
    public const string Tag = "Email templates";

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
            .WithTags(Tag)
            .RequireAuthorization(IdentityPolicies.Owner)
            .WithMetadata(new RequestSizeLimitAttribute(TemplateBodyBytes));

        // Every call may meet the provider's refusal of the template (422) or its failure (502); one naming a template, a
        // template it does not know (404).
        group.MapGet("/", ListTemplates).WithName(nameof(ListTemplates)).AnswersTheProvider();
        group.MapGet("/{id}", GetTemplate).WithName(nameof(GetTemplate)).NamesATemplate().AnswersTheProvider();
        group.MapPost("/", CreateTemplate).WithName(nameof(CreateTemplate)).AnswersTheProvider();
        group.MapPatch("/{id}", UpdateTemplate).WithName(nameof(UpdateTemplate)).NamesATemplate().AnswersTheProvider();
        group.MapDelete("/{id}", DeleteTemplate).WithName(nameof(DeleteTemplate)).NamesATemplate().AnswersTheProvider();
        group.MapPost("/{id}/publish", PublishTemplate).WithName(nameof(PublishTemplate)).NamesATemplate().AnswersTheProvider();

        return app;
    }

    private static RouteHandlerBuilder NamesATemplate(this RouteHandlerBuilder route) =>
        route.ProducesError(StatusCodes.Status404NotFound, EmailTemplateErrors.NotFound);

    private static RouteHandlerBuilder AnswersTheProvider(this RouteHandlerBuilder route) => route
        .ProducesError(StatusCodes.Status422UnprocessableEntity, EmailTemplateErrors.Rejected)
        .ProducesError(StatusCodes.Status502BadGateway, PlatformErrorCodes.UpstreamFailure);

    /// <summary>List the email templates</summary>
    /// <remarks>Every template the email provider keeps, published or not.</remarks>
    internal static async Task<Ok<List<EmailTemplateSummary>>> ListTemplates(IResend resend, CancellationToken ct)
    {
        var response = await resend.TemplateListAsync(cancellationToken: ct);
        return response.Success
            ? TypedResults.Ok(response.Content.Data.Select(SummaryOf).ToList())
            : throw ProviderFailure(response.Exception, templateId: null);
    }

    /// <summary>Read an email template</summary>
    /// <remarks>The template whole, as its last version stands, published or not.</remarks>
    /// <param name="id">The template's id or alias.</param>
    internal static async Task<Ok<EmailTemplate>> GetTemplate(string id, IResend resend, CancellationToken ct)
    {
        var response = await resend.TemplateRetrieveAsync(id, ct);
        return response.Success
            ? TypedResults.Ok(TemplateOf(response.Content))
            : throw ProviderFailure(response.Exception, id);
    }

    /// <summary>Make an email template</summary>
    /// <remarks>A draft: no email is made of it until it is published.</remarks>
    /// <param name="template">The template's content.</param>
    internal static async Task<Created<CreatedEmailTemplate>> CreateTemplate(
        EmailTemplateContent template, IResend resend, CancellationToken ct)
    {
        await Validator.ValidateAndThrowAsync(template, ct);
        var response = await resend.TemplateCreateAsync(TheProvidersTemplate(template), ct);
        return response.Success
            ? TypedResults.Created($"/admin/email-templates/{response.Content}", new CreatedEmailTemplate(response.Content))
            : throw ProviderFailure(response.Exception, templateId: null);
    }

    /// <summary>Change an email template</summary>
    /// <remarks>The change is a draft: emails are made of the published version until the template is published again.</remarks>
    /// <param name="id">The template's id or alias.</param>
    /// <param name="template">The template's new content.</param>
    internal static async Task<NoContent> UpdateTemplate(
        string id, EmailTemplateContent template, IResend resend, CancellationToken ct)
    {
        await Validator.ValidateAndThrowAsync(template, ct);
        var response = await resend.TemplateUpdateAsync(id, TheProvidersTemplate(template), ct);
        return response.Success
            ? TypedResults.NoContent()
            : throw ProviderFailure(response.Exception, id);
    }

    /// <summary>Remove an email template</summary>
    /// <remarks>An email the service sends by its alias fails while no template holds the alias.</remarks>
    /// <param name="id">The template's id or alias.</param>
    internal static async Task<NoContent> DeleteTemplate(string id, IResend resend, CancellationToken ct)
    {
        var response = await resend.TemplateDeleteAsync(id, ct);
        return response.Success
            ? TypedResults.NoContent()
            : throw ProviderFailure(response.Exception, id);
    }

    /// <summary>Publish an email template</summary>
    /// <remarks>Its last version becomes the one emails are made of.</remarks>
    /// <param name="id">The template's id or alias.</param>
    internal static async Task<NoContent> PublishTemplate(string id, IResend resend, CancellationToken ct)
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

    // The provider's terms carried over into the service's and back, field by field: its sender address is the sender
    // here, a variable's key its name, its moments the times in UTC.

    private static EmailTemplateSummary SummaryOf(TemplateSummary template) => new(
        template.Id, template.Name, template.Alias, StatusOf(template.Status),
        template.MomentCreated, template.MomentUpdated, template.MomentPublished);

    private static EmailTemplate TemplateOf(Template template) => new(
        template.Id, template.Name, template.Alias, StatusOf(template.Status),
        template.From?.ToString(), template.Subject, template.ReplyTo?.Select(address => address.ToString()).ToList(),
        template.HtmlBody, template.TextBody,
        [.. (template.Variables ?? []).Select(variable => new EmailTemplateVariable(variable.Key, TypeOf(variable.Type)))],
        template.HasUnpublishedVersions, template.MomentCreated, template.MomentUpdated, template.MomentPublished);

    private static TemplateData TheProvidersTemplate(EmailTemplateContent template) => new()
    {
        Name = template.Name,
        Alias = template.Alias,
        From = template.Sender is null ? null : EmailAddress.Parse(template.Sender),
        Subject = template.Subject,
        ReplyTo = template.ReplyTo is null ? null : EmailAddressList.From(template.ReplyTo),
        HtmlBody = template.Html,
        TextBody = template.Text,
        Variables = template.Variables?
            .Select(variable => new TemplateVariable { Key = variable.Name, Type = TheProvidersType(variable.Type) })
            .ToList(),
    };

    private static EmailTemplateStatus StatusOf(TemplateStatus status) => status switch
    {
        TemplateStatus.Draft => EmailTemplateStatus.Draft,
        TemplateStatus.Published => EmailTemplateStatus.Published,
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, "A template status the service does not know.")
    };

    private static EmailTemplateVariableType TypeOf(TemplateVariableType type) => type switch
    {
        TemplateVariableType.String => EmailTemplateVariableType.String,
        TemplateVariableType.Number => EmailTemplateVariableType.Number,
        TemplateVariableType.Boolean => EmailTemplateVariableType.Boolean,
        TemplateVariableType.Object => EmailTemplateVariableType.Object,
        TemplateVariableType.List => EmailTemplateVariableType.List,
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "A variable's type the service does not know.")
    };

    private static TemplateVariableType TheProvidersType(EmailTemplateVariableType type) => type switch
    {
        EmailTemplateVariableType.String => TemplateVariableType.String,
        EmailTemplateVariableType.Number => TemplateVariableType.Number,
        EmailTemplateVariableType.Boolean => TemplateVariableType.Boolean,
        EmailTemplateVariableType.Object => TemplateVariableType.Object,
        EmailTemplateVariableType.List => TemplateVariableType.List,
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "A variable's type the provider does not know.")
    };

    /// <summary>
    /// A template the routes pass on carries its variables — an empty list for none: the provider's SDK cannot leave the
    /// field out, the provider takes no null, and an empty list in an update would clear the template's variables.
    /// </summary>
    private sealed class TemplateValidator : AbstractValidator<EmailTemplateContent>
    {
        public TemplateValidator() => RuleFor(template => template.Variables).NotNull();
    }
}

/// <summary>The refusals of the email-template routes, each with its code as a constant.</summary>
public static class EmailTemplateErrors
{
    /// <summary>A template the email provider does not know by the id or the alias given.</summary>
    public const string NotFound = "EmailTemplate.NotFound";

    /// <summary>A call the email provider refused as invalid, its reason in the answer's parameters.</summary>
    public const string Rejected = "EmailTemplate.Rejected";
}

/// <summary>A template the email provider keeps, as a list of them names it.</summary>
/// <param name="Id">The template's id.</param>
/// <param name="Name">Its name, for the owner.</param>
/// <param name="Alias">The name the service sends it by, the same in every environment; null when it has none.</param>
/// <param name="Status">Whether it is published.</param>
/// <param name="CreatedAtUtc">When it was made.</param>
/// <param name="UpdatedAtUtc">When it was last changed.</param>
/// <param name="PublishedAtUtc">When it was last published; null while it never was.</param>
public sealed record EmailTemplateSummary(
    Guid Id, string Name, string? Alias, EmailTemplateStatus Status,
    DateTime CreatedAtUtc, DateTime UpdatedAtUtc, DateTime? PublishedAtUtc);

/// <summary>A template the email provider keeps, whole — its last version, published or not.</summary>
/// <param name="Id">The template's id.</param>
/// <param name="Name">Its name, for the owner.</param>
/// <param name="Alias">The name the service sends it by, the same in every environment; null when it has none.</param>
/// <param name="Status">Whether it is published.</param>
/// <param name="Sender">
/// Whom an email made of it comes from — an address, or a name and an address (<c>Name &lt;address&gt;</c>); null when
/// it names none.
/// </param>
/// <param name="Subject">The subject of an email made of it; null when it names none.</param>
/// <param name="ReplyTo">The addresses a reply goes to; null when it names none.</param>
/// <param name="Html">The email's HTML, a variable written in it as <c>{{{name}}}</c>.</param>
/// <param name="Text">The email's plain text; null when it has none.</param>
/// <param name="Variables">The values an email made of it fills in.</param>
/// <param name="HasUnpublishedChanges">Whether it was changed since it was last published — a change is sent only once published.</param>
/// <param name="CreatedAtUtc">When it was made.</param>
/// <param name="UpdatedAtUtc">When it was last changed.</param>
/// <param name="PublishedAtUtc">When it was last published; null while it never was.</param>
public sealed record EmailTemplate(
    Guid Id, string Name, string? Alias, EmailTemplateStatus Status,
    string? Sender, string? Subject, IReadOnlyList<string>? ReplyTo, string Html, string? Text,
    IReadOnlyList<EmailTemplateVariable> Variables, bool HasUnpublishedChanges,
    DateTime CreatedAtUtc, DateTime UpdatedAtUtc, DateTime? PublishedAtUtc);

/// <summary>A template's content, as the owner makes it or changes it; an email is made of it once it is published.</summary>
/// <param name="Name">Its name, for the owner.</param>
/// <param name="Alias">The name the service sends it by; a change without one keeps the one it has.</param>
/// <param name="Sender">
/// Whom an email made of it comes from — an address, or a name and an address (<c>Name &lt;address&gt;</c>); a change
/// without one keeps the one it has.
/// </param>
/// <param name="Subject">The subject of an email made of it; a change without one keeps the one it has.</param>
/// <param name="ReplyTo">The addresses a reply goes to; a change without them keeps the ones it has.</param>
/// <param name="Html">The email's HTML, a variable written in it as <c>{{{name}}}</c>.</param>
/// <param name="Text">The email's plain text; a change without one keeps the one it has.</param>
/// <param name="Variables">The values an email made of it fills in — required, an empty list for none: it replaces the template's.</param>
public sealed record EmailTemplateContent(
    string Name, string? Alias, string? Sender, string? Subject, IReadOnlyList<string>? ReplyTo, string Html, string? Text,
    IReadOnlyList<EmailTemplateVariable>? Variables);

// The provider's fallback value of a variable is not carried: its SDK writes and reads it under a name the provider does
// not use (`fallbackValue`, the provider's `fallback_value`), so it would never reach the provider nor come back.

/// <summary>A value an email made of a template fills in.</summary>
/// <param name="Name">The name the template writes it by, <c>{{{name}}}</c>.</param>
/// <param name="Type">The kind of value it takes.</param>
public sealed record EmailTemplateVariable(string Name, EmailTemplateVariableType Type);

/// <summary>
/// Whether a template is sent: <c>Draft</c> — made and never published, so no email is made of it; <c>Published</c> — an
/// email is made of its last published version.
/// </summary>
public enum EmailTemplateStatus
{
    Draft,
    Published
}

/// <summary>
/// The kind of value a template's variable takes: <c>String</c>, <c>Number</c>, <c>Boolean</c>, <c>Object</c> — a JSON
/// object — or <c>List</c> — a list of values.
/// </summary>
public enum EmailTemplateVariableType
{
    String,
    Number,
    Boolean,
    Object,
    List
}

/// <summary>The template just made.</summary>
/// <param name="TemplateId">The id the provider gave it.</param>
public sealed record CreatedEmailTemplate(Guid TemplateId);
