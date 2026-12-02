using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Platform.Shared.Messaging;
using TurnBasedGame.IdentityService.Infrastructure.Data;
using TurnBasedGame.IdentityService.Infrastructure.Messaging;

namespace TurnBasedGame.IdentityService.Infrastructure;

public static class MessagingServiceCollectionExtensions
{
    /// <summary>
    /// Configures MassTransit with RabbitMQ and the EF Core transactional outbox (Bus Outbox): the domain events go out
    /// through it, and the service consumes its own email requests — the confirmation, the password reset and its notice,
    /// the e-mail change's link and its notice, the notice of an attempt on an account's address, the links changing the
    /// passkeys — to send them apart from the request that asked. The broker is
    /// <c>RabbitMQ:Host</c>, required.
    /// </summary>
    public static IServiceCollection AddIdentityMessaging(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddPlatformMassTransit<IdentityDbContext>(
            configuration,
            cfg =>
            {
                cfg.AddConsumer<EmailConfirmationRequestedConsumer>();
                cfg.AddConsumer<PasswordResetRequestedConsumer>();
                cfg.AddConsumer<PasswordResetNoticeConsumer>();
                cfg.AddConsumer<EmailChangeRequestedConsumer>();
                cfg.AddConsumer<EmailChangeNoticeConsumer>();
                cfg.AddConsumer<AddressAttemptNoticeConsumer>();
                cfg.AddConsumer<PasskeyAdditionRequestedConsumer>();
                cfg.AddConsumer<PasskeyRemovalRequestedConsumer>();
            });

        return services;
    }
}
