using FluentAssertions;
using MediatR;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using NUnit.Framework;
using Platform.Shared.Infrastructure;
using Platform.Shared.Kernel.Abstractions;
using Testcontainers.PostgreSql;
using TurnBasedGame.IdentityService.Application.Commands.BanPlayer;
using TurnBasedGame.IdentityService.Application.Commands.UnbanPlayer;
using TurnBasedGame.IdentityService.Application.Commands.UpdateDisplayName;
using TurnBasedGame.IdentityService.Application.Queries.GetAdminPlayers;
using TurnBasedGame.IdentityService.Application.Queries.GetMyProfile;
using TurnBasedGame.IdentityService.Application.Queries.GetPlayerById;
using TurnBasedGame.IdentityService.Application.Validation;
using TurnBasedGame.IdentityService.Domain.Entities;
using TurnBasedGame.IdentityService.Domain.Repositories;
using TurnBasedGame.IdentityService.Infrastructure;
using TurnBasedGame.IdentityService.Infrastructure.Data;

namespace TurnBasedGame.IdentityService.Integration.Tests;

[TestFixture]
public sealed class PlayerProfileScenariosTests
{
    private PostgreSqlContainer _container = null!;
    private ServiceProvider _provider = null!;

    [OneTimeSetUp]
    public async Task OneTimeSetUp()
    {
        _container = new PostgreSqlBuilder("postgres:16-alpine")
            .WithDatabase("identity_service")
            .WithUsername("identity_service_user")
            .WithPassword("test")
            .Build();

        await _container.StartAsync();

        var services = new ServiceCollection();
        services.AddLogging();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = _container.GetConnectionString()
            })
            .Build();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddIdentityInfrastructure(configuration, new TestWebHostEnvironment());
        services.AddScoped<ICurrentUserProvider, TestCurrentUserProvider>();
        services.AddMediatR(cfg => cfg.RegisterServicesFromAssembly(typeof(UpdateDisplayNameCommand).Assembly));
        services.AddPlatformBehaviors();
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(ValidationBehavior<,>));

        _provider = services.BuildServiceProvider();

        using var scope = _provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        await db.Database.MigrateAsync();
    }

    [OneTimeTearDown]
    public async Task OneTimeTearDown()
    {
        if (_provider is not null)
        {
            await _provider.DisposeAsync();
        }

        if (_container is not null)
        {
            await _container.DisposeAsync();
        }
    }

    [SetUp]
    public async Task SetUp()
    {
        using var scope = _provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        db.PlayerProfiles.RemoveRange(db.PlayerProfiles);
        await db.SaveChangesAsync();
    }

    [Test]
    public async Task CreateProfile_ThenRead_ShouldReturnProfile()
    {
        var scope = _provider.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<IPlayerProfileRepository>();
        var userId = Guid.CreateVersion7();
        var profile = PlayerProfile.Create(userId, "Alice");
        await repo.AddAsync(profile, ct: CancellationToken.None);
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        await db.SaveChangesAsync();

        var mediator = scope.ServiceProvider.GetRequiredService<IMediator>();
        var result = await mediator.Send(new GetMyProfileQuery(userId));

        result.Should().NotBeNull();
        result!.DisplayName.Should().Be("Alice");
        result.IsBanned.Should().BeFalse();
    }

    [Test]
    public async Task BanPlayer_ThenUnban_ShouldToggleFlags()
    {
        var scope = _provider.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<IPlayerProfileRepository>();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var mediator = scope.ServiceProvider.GetRequiredService<IMediator>();

        var profile = PlayerProfile.Create(Guid.CreateVersion7(), "Bob");
        await repo.AddAsync(profile, ct: CancellationToken.None);
        await db.SaveChangesAsync();

        var adminId = Guid.CreateVersion7();
        var banResult = await mediator.Send(new BanPlayerCommand(profile.Id, adminId, "Griefing"));

        banResult.IsSuccess.Should().BeTrue();

        var banned = await mediator.Send(new GetPlayerByIdQuery(profile.Id));
        banned.Should().NotBeNull();
        banned!.IsBanned.Should().BeTrue();
        banned.BanReason.Should().Be("Griefing");

        var unbanResult = await mediator.Send(new UnbanPlayerCommand(profile.Id));

        unbanResult.IsSuccess.Should().BeTrue();

        var unbanned = await mediator.Send(new GetPlayerByIdQuery(profile.Id));
        unbanned.Should().NotBeNull();
        unbanned!.IsBanned.Should().BeFalse();
    }

    [Test]
    public async Task UpdateDisplayName_ShouldPersist()
    {
        var scope = _provider.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<IPlayerProfileRepository>();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var mediator = scope.ServiceProvider.GetRequiredService<IMediator>();

        var profile = PlayerProfile.Create(Guid.CreateVersion7(), "OldName");
        await repo.AddAsync(profile, ct: CancellationToken.None);
        await db.SaveChangesAsync();

        var result = await mediator.Send(new UpdateDisplayNameCommand(profile.UserId, "NewName"));

        result.IsSuccess.Should().BeTrue();

        var updated = await mediator.Send(new GetPlayerByIdQuery(profile.Id));
        updated!.DisplayName.Should().Be("NewName");
    }

    [Test]
    public async Task GetAdminPlayers_ShouldPaginate()
    {
        var scope = _provider.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<IPlayerProfileRepository>();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();

        for (var i = 0; i < 5; i++)
        {
            var p = PlayerProfile.Create(Guid.CreateVersion7(), $"Player{i}");
            await repo.AddAsync(p, ct: CancellationToken.None);
        }
        await db.SaveChangesAsync();

        var mediator = scope.ServiceProvider.GetRequiredService<IMediator>();
        var (items, totalCount) = await mediator.Send(new GetAdminPlayersQuery(1, 3));

        items.Should().HaveCount(3);
        totalCount.Should().Be(5);
    }
}

/// <summary>
/// Test stub for the audit interceptor's current-user dependency. There is no HTTP
/// context in integration tests, so a fixed user ID is supplied.
/// </summary>
internal sealed class TestCurrentUserProvider : ICurrentUserProvider
{
    public string? CurrentUserId => null;
}

internal sealed class TestWebHostEnvironment : IWebHostEnvironment
{
    public string ApplicationName { get; set; } = "Test";
    public string EnvironmentName { get; set; } = "Testing";
    public string ContentRootPath { get; set; } = Directory.GetCurrentDirectory();
    public string WebRootPath { get; set; } = Directory.GetCurrentDirectory();
    public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
    public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
}
