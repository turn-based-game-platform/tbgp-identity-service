using FluentAssertions;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using Platform.Shared.Web;
using TurnBasedGame.IdentityService.Api.Endpoints;
using TurnBasedGame.IdentityService.Application.Avatars;

namespace TurnBasedGame.IdentityService.Integration.Tests;

/// <summary>
/// The routes that take a body past the platform's default declare their own limit, and only they: an avatar's upload
/// (the largest picture and its form) and an email template's create or change (its HTML). The limit itself is
/// enforced by Kestrel, proven by the platform's libraries; the test host is no Kestrel, so this reads what each route
/// declares.
/// </summary>
[TestFixture]
public sealed class RequestBodyLimitTests : IdentityIntegrationTestBase
{
    [TestCase("PUT", "/players/me/avatar", IdentityEndpoints.AvatarUploadBytes)]
    [TestCase("POST", "/admin/email-templates/", EmailTemplateEndpoints.TemplateBodyBytes)]
    [TestCase("PATCH", "/admin/email-templates/{id}", EmailTemplateEndpoints.TemplateBodyBytes)]
    public void RouteTakingMore_ShouldDeclareItsLimit(string method, string route, long bytes) =>
        LimitOf(method, route).Should().Be(bytes);

    [Test]
    public void AvatarLimit_ShouldHoldTheLargestPictureAndItsForm() =>
        IdentityEndpoints.AvatarUploadBytes.Should().BeGreaterThan(AvatarSizes.MaxSourceBytes);

    [Test]
    public void EveryOtherRoute_ShouldKeepThePlatformsDefault()
    {
        var declaring = Endpoints()
            .Where(e => e.Metadata.GetMetadata<IRequestSizeLimitMetadata>() is not null)
            .Select(e => e.RoutePattern.RawText)
            .Distinct();

        declaring.Should().BeEquivalentTo("/players/me/avatar", "/admin/email-templates/", "/admin/email-templates/{id}",
            "/admin/email-templates/{id}/publish");
        RequestLimits.DefaultBodyBytes.Should().BeLessThan(EmailTemplateEndpoints.TemplateBodyBytes);
    }

    private long? LimitOf(string method, string route) => Endpoints()
        .Single(e => e.RoutePattern.RawText == route
                     && e.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods.Contains(method) == true)
        .Metadata.GetMetadata<IRequestSizeLimitMetadata>()?.MaxRequestBodySize;

    private IEnumerable<RouteEndpoint> Endpoints() =>
        Factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>();
}
