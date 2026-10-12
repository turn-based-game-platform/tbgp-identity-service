using Microsoft.Extensions.DependencyInjection;
using Platform.Shared.Infrastructure;
using Platform.Shared.Infrastructure.Persistence;
using TurnBasedGame.IdentityService.Infrastructure.Data;
using TurnBasedGame.IdentityService.Infrastructure.Messaging;
using TurnBasedGame.IdentityService.Infrastructure.Repositories;
using TurnBasedGame.IdentityService.Domain.Repositories;

namespace TurnBasedGame.IdentityService.Infrastructure;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddIdentityInfrastructure(
        this IServiceCollection services, string connectionString)
    {
        services.AddPlatformDbContext<IdentityDbContext>(connectionString);

        services.AddPlatformInfrastructure();
        services.AddScoped<IDomainEventMapper, IdentityDomainEventMapper>();

        services.AddScoped<IPlayerProfileRepository, PlayerProfileRepository>();

        return services;
    }
}
