using MassTransit;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Platform.Shared.Contracts.IdentityService;
using Platform.Shared.Messaging;
using TurnBasedGame.IdentityService.Infrastructure.Data;

namespace TurnBasedGame.IdentityService.Infrastructure;

public static class MessagingServiceCollectionExtensions
{
    /// <summary>
    /// Configures MassTransit with the EF Core transactional outbox (Bus Outbox) and
    /// a Kafka rider with 1 producer (user banned).
    /// </summary>
    public static IServiceCollection AddIdentityMessaging(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var kafkaBootstrapServers = configuration["Kafka:BootstrapServers"] ?? "localhost:9092";

        services.AddPlatformMassTransit<IdentityDbContext>(
            kafkaBootstrapServers,
            "identity-service",
            rider => rider.AddProducer<UserBannedEvent>("identity-service.user-banned"));

        return services;
    }
}