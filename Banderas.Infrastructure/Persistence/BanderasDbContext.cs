using Banderas.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Banderas.Infrastructure.Persistence;

public sealed class BanderasDbContext : DbContext
{
    public BanderasDbContext(DbContextOptions<BanderasDbContext> options)
        : base(options) { }

    public DbSet<Flag> Flags => Set<Flag>();

    public DbSet<Project> Projects => Set<Project>();

    public DbSet<Domain.Entities.Environment> Environments => Set<Domain.Entities.Environment>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(BanderasDbContext).Assembly);

        modelBuilder.Entity<Flag>().Property(p => p.Version).IsRowVersion();
    }
}
