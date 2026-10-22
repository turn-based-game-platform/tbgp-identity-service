using MassTransit;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using TurnBasedGame.IdentityService.Domain.Entities;

namespace TurnBasedGame.IdentityService.Infrastructure.Data;

/// <summary>
/// Identity + OpenIddict + product data context. Hosts ASP.NET Core Identity users/roles
/// (the account system behind <see cref="PlayerProfile.UserId"/>) alongside the product
/// <see cref="PlayerProfile"/> aggregate and the MassTransit transactional outbox.
/// </summary>
public sealed class IdentityDbContext : IdentityDbContext<IdentityUser<Guid>, IdentityRole<Guid>, Guid>
{
    public DbSet<PlayerProfile> PlayerProfiles => Set<PlayerProfile>();

    public IdentityDbContext(DbContextOptions<IdentityDbContext> options) : base(options) { }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.ApplyConfigurationsFromAssembly(typeof(IdentityDbContext).Assembly);
        builder.AddTransactionalOutboxEntities();

        // OpenIddict applications/authorizations/scopes/tokens tables.
        builder.UseOpenIddict<Guid>();
    }
}
