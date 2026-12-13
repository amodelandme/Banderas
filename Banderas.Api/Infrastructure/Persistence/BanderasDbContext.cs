using Banderas.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Banderas.Api.Infrastructure.Persistence;

public sealed class BanderasDbContext : DbContext
{
    public BanderasDbContext(DbContextOptions<BanderasDbContext> options)
        : base(options) { }

    public DbSet<Project> Projects => Set<Project>();

    public DbSet<Domain.Entities.Environment> Environments => Set<Domain.Entities.Environment>();

    public DbSet<FlagDefinition> FlagDefinitions => Set<FlagDefinition>();

    public DbSet<EnvironmentConfig> EnvironmentConfigs => Set<EnvironmentConfig>();

    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();

    public DbSet<SdkKey> SdkKeys => Set<SdkKey>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(BanderasDbContext).Assembly);
    }
}
