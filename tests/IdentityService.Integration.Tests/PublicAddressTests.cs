using System.Net;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using NUnit.Framework;

namespace TurnBasedGame.IdentityService.Integration.Tests;

/// <summary>
/// The service's public address, <c>Auth:PublicAddress</c>: the issuer of its tokens whatever address a request came in
/// by, and its scheme decides whether the endpoints take only https requests. Here it is https, behind an edge proxy the
/// service trusts.
/// </summary>
[TestFixture]
public sealed class PublicAddressTests : IdentityIntegrationTestBase
{
    private const string Address = "https://auth.example";
    private const string EdgeProxy = "10.0.0.5";
    private const string Discovery = "/.well-known/openid-configuration";

    protected override void ConfigureSettings(IWebHostBuilder builder)
    {
        builder.UseSetting("Auth:PublicAddress", Address);
        builder.UseSetting("ForwardedHeaders:KnownProxies:0", EdgeProxy);
    }

    [Test]
    public async Task TheIssuer_ShouldBeThePublicAddress_WhateverAddressTheRequestCameBy()
    {
        using var client = Factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        var response = await client.GetAsync(Discovery);

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        (await IssuerOf(response)).Should().Be($"{Address}/");
    }

    [Test]
    public async Task OnAnHttpsAddress_ARequestOverPlainHttp_ShouldBeRefused()
    {
        using var client = CreateClient();

        var response = await client.GetAsync(Discovery);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest, await response.Content.ReadAsStringAsync());
    }

    [Test]
    public async Task BehindTheTrustedProxy_ARequestForwardedAsHttps_ShouldBeServed()
    {
        using var client = CreateClient(EdgeProxy);
        client.DefaultRequestHeaders.Add("X-Forwarded-Proto", "https");

        var response = await client.GetAsync(Discovery);

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        (await IssuerOf(response)).Should().Be($"{Address}/");
    }

    [Test]
    public void APlainHttpAddressThatIsNotLocal_ShouldStopTheStart_NamingTheKey()
    {
        using var service = Factory.WithWebHostBuilder(builder => builder.UseSetting("Auth:PublicAddress", "http://auth.example"));

        var start = () => service.Server;

        start.Should().Throw<Exception>().Where(failure => failure.ToString().Contains("Auth:PublicAddress must be an https address"));
    }

    private static async Task<string?> IssuerOf(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.GetProperty("issuer").GetString();
}
