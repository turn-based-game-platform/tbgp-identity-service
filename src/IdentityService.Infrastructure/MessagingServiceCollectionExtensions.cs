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
    /// Configures MassTransit with RabbitMQ and the EF Core transactional outbox
    /// (Bus Outbox). Producer-only service — publishes <c>UserBannedEvent</c> via
    /// <c>IPublishEndpoint</c> (routed by message type through the exchange).
    /// </summary>
    public static IServiceCollection AddIdentityMessaging(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var rabbitMqHost = configuration["RabbitMQ:Host"] ?? "localhost";

        services.AddPlatformMassTransit<IdentityDbContext>(rabbitMqHost);

        return services;
    }
}