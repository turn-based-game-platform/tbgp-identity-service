using MassTransit;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TurnBasedGame.Contracts.IdentityService;
using Platform.Shared.Messaging;
using TurnBasedGame.IdentityService.Infrastructure.Data;
using TurnBasedGame.IdentityService.Infrastructure.Messaging;

namespace TurnBasedGame.IdentityService.Infrastructure;

public static class MessagingServiceCollectionExtensions
{
    /// <summary>
    /// Configures MassTransit with RabbitMQ and the EF Core transactional outbox
    /// (Bus Outbox). Publishes <c>UserBannedEvent</c> via <c>IPublishEndpoint</c> and
    /// self-consumes <c>EmailConfirmationRequestedEvent</c> to send the confirmation
    /// email asynchronously (decoupled from registration). The broker is <c>RabbitMQ:Host</c>, required.
    /// </summary>
    public static IServiceCollection AddIdentityMessaging(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddPlatformMassTransit<IdentityDbContext>(
            configuration,
            cfg => cfg.AddConsumer<EmailConfirmationRequestedConsumer>());

        return services;
    }
}
