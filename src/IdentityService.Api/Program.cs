using FluentValidation;
using MassTransit;
using MediatR;
using Platform.Shared.Contracts.IdentityService;
using Platform.Shared.Infrastructure;
using Platform.Shared.Messaging;
using Platform.Shared.Web;
using Serilog;
using Serilog.Events;
using TurnBasedGame.IdentityService.Api.Endpoints;
using TurnBasedGame.IdentityService.Application.Commands.UpdateDisplayName;
using TurnBasedGame.IdentityService.Application.Validation;
using TurnBasedGame.IdentityService.Infrastructure;
using TurnBasedGame.IdentityService.Infrastructure.Data;

Log.Logger = new LoggerConfiguration()
    .MinimumLevel.Information()
    .MinimumLevel.Override("Microsoft.AspNetCore", LogEventLevel.Warning)
    .Enrich.FromLogContext()
    .WriteTo.Console(outputTemplate: "[{Timestamp:HH:mm:ss} {Level:u3}] {Message:lj}{NewLine}{Exception}")
    .CreateBootstrapLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);

    builder.Host.UseSerilog((ctx, services, cfg) => cfg
        .ReadFrom.Configuration(ctx.Configuration)
        .ReadFrom.Services(services)
        .Enrich.FromLogContext());

    builder.Services.AddEndpointsApiExplorer();
    builder.Services.AddPlatformOpenApi();

    var connectionString = builder.Configuration.GetConnectionString("Default")
        ?? throw new InvalidOperationException("Connection string 'Default' is required.");

    builder.Services.AddIdentityInfrastructure(connectionString);

    var kafkaServers = builder.Configuration["Kafka:BootstrapServers"]
        ?? throw new InvalidOperationException("Kafka:BootstrapServers is required.");
    builder.Services.AddPlatformMassTransit<IdentityDbContext>(
        kafkaServers,
        "identity-service",
        rider => rider.AddProducer<UserBannedEvent>("identity-service.user-banned"));

    builder.Services.AddMediatR(cfg => cfg.RegisterServicesFromAssembly(typeof(UpdateDisplayNameCommand).Assembly));
    builder.Services.AddValidatorsFromAssembly(typeof(UpdateDisplayNameCommand).Assembly);
    // Platform behaviors first (Logging wraps SaveChanges), then service ValidationBehavior.
    builder.Services.AddPlatformBehaviors();
    builder.Services.AddTransient(typeof(IPipelineBehavior<,>), typeof(ValidationBehavior<,>));

    builder.Services.AddPlatformWeb();

    var app = builder.Build();

    if (app.Environment.IsDevelopment())
    {
        app.UsePlatformSwagger();
    }

    app.UseAuthentication();
    app.UseAuthorization();

    app.MapIdentityEndpoints();
    app.UsePlatformWeb();

    app.Run();
}
catch (Exception ex)
{
    Log.Fatal(ex, "Application terminated unexpectedly");
}
finally
{
    Log.CloseAndFlush();
}
