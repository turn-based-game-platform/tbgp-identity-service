using FluentValidation;
using MediatR;
using Platform.Shared.Infrastructure;
using Platform.Shared.Web;
using Serilog;
using TurnBasedGame.IdentityService.Api.Endpoints;
using TurnBasedGame.IdentityService.Application.Commands.Register;
using TurnBasedGame.IdentityService.Application.Validation;
using TurnBasedGame.IdentityService.Infrastructure;

LoggingExtensions.ConfigurePlatformBootstrapLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);

    builder.UsePlatformSerilog();

    builder.Services.AddEndpointsApiExplorer();
    builder.Services.AddPlatformOpenApi();

    builder.Services.AddIdentityInfrastructure(builder.Configuration);
    builder.Services.AddIdentityMessaging(builder.Configuration);
    builder.Services.AddIdentityOpenIddict(builder.Configuration);

    builder.Services.AddMediatR(cfg => cfg.RegisterServicesFromAssembly(typeof(RegisterCommand).Assembly));
    builder.Services.AddValidatorsFromAssembly(typeof(RegisterCommand).Assembly);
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
    throw;
}
finally
{
    Log.CloseAndFlush();
}

/// <summary>
/// Exposed for integration tests (WebApplicationFactory).
/// </summary>
public partial class Program { }
