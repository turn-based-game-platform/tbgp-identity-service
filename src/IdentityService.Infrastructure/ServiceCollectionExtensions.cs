using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Platform.Shared.Infrastructure;
using Platform.Shared.Infrastructure.Persistence;
using Platform.Shared.Storage;
using Resend;
using TurnBasedGame.IdentityService.Application.Abstractions;
using TurnBasedGame.IdentityService.Infrastructure.Auth;
using TurnBasedGame.IdentityService.Infrastructure.Data;
using TurnBasedGame.IdentityService.Infrastructure.Messaging;
using TurnBasedGame.IdentityService.Infrastructure.Repositories;
using TurnBasedGame.IdentityService.Infrastructure.Services;
using TurnBasedGame.IdentityService.Domain.Repositories;

namespace TurnBasedGame.IdentityService.Infrastructure;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddIdentityInfrastructure(
        this IServiceCollection services, IConfiguration configuration, IWebHostEnvironment environment)
    {
        var connectionString = configuration.GetConnectionString("Default")
            ?? throw new InvalidOperationException("Connection string 'Default' is required.");

        services.AddPlatformDbContext<IdentityDbContext>(connectionString);

        services.AddPlatformInfrastructure();
        services.AddScoped<IDomainEventMapper, IdentityDomainEventMapper>();

        services.AddScoped<IPlayerProfileRepository, PlayerProfileRepository>();
        services.AddScoped<IAccountService, AccountService>();

        // Outbound email via the Resend SDK. The API token is read from the "Resend"
        // configuration section (user-secrets/env in real environments — never git).
        var resendOptions = configuration.GetSection(ResendOptions.SectionName).Get<ResendOptions>()
            ?? new ResendOptions();
        services.AddOptions<ResendOptions>()
            .Bind(configuration.GetSection(ResendOptions.SectionName));
        services.AddResend(o => o.ApiToken = resendOptions.ApiKey);

        // Development uses a file-based sender (no real emails); production uses Resend.
        services.AddOptions<DevEmailOptions>()
            .Bind(configuration.GetSection(DevEmailOptions.SectionName));
        if (environment.IsDevelopment())
        {
            services.AddScoped<IEmailSender, FileEmailSender>();
        }
        else
        {
            services.AddScoped<IEmailSender, ResendEmailSender>();
        }

        // Avatar storage (MinIO/S3 via Platform.Shared.Storage).
        services.AddPlatformObjectStorage(configuration);

        // ASP.NET Core Identity (account system behind PlayerProfile.UserId).
        services.AddIdentity<IdentityUser<Guid>, IdentityRole<Guid>>(options =>
            {
                options.User.RequireUniqueEmail = true;
                options.Password.RequiredLength = 8;
                options.Password.RequireDigit = false;
                options.Password.RequireNonAlphanumeric = false;
                options.Password.RequireUppercase = false;
                options.Password.RequireLowercase = false;
            })
            .AddEntityFrameworkStores<IdentityDbContext>()
            .AddDefaultTokenProviders();

        return services;
    }
}
