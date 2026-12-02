using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.DependencyInjection;
using Platform.Shared.Infrastructure.Persistence;
using TurnBasedGame.IdentityService.Infrastructure.Data;

namespace TurnBasedGame.IdentityService.Infrastructure;

/// <summary>
/// Design-time factory for <see cref="IdentityDbContext"/>, used by `dotnet ef`
/// to generate migrations without running the application — on the platform database configuration the
/// service runs on, so the migrations describe the schema it really uses (snake_case names, Identity's schema version).
/// </summary>
public sealed class IdentityDbContextFactory : IDesignTimeDbContextFactory<IdentityDbContext>
{
    public IdentityDbContext CreateDbContext(string[] args)
    {
        // Identity reads its schema's version from the application's options, as the running service gives them.
        var application = new ServiceCollection()
            .Configure<IdentityOptions>(identity => identity.Stores.SchemaVersion = IdentityDbContext.IdentitySchema)
            .BuildServiceProvider();

        var options = new DbContextOptionsBuilder<IdentityDbContext>()
            .UsePlatformNpgsql("Host=localhost;Port=5432;Database=identity_service;Username=identity_service_user;Password=dev")
            .UseApplicationServiceProvider(application)
            .Options;

        return new IdentityDbContext(options);
    }
}
