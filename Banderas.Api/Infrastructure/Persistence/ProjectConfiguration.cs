using Banderas.Domain.Entities;
using Banderas.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Environment = Banderas.Domain.Entities.Environment;

namespace Banderas.Api.Infrastructure.Persistence;

public sealed class ProjectConfiguration : IEntityTypeConfiguration<Project>
{
    /// <summary>The unique index on the Project key. Named so a 23505 violation can be identified.</summary>
    internal const string KeyIndexName = "ux_projects_key";

    public void Configure(EntityTypeBuilder<Project> builder)
    {
        builder.ToTable("projects");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Key).IsRequired().HasMaxLength(ScopeKey.MaxLength);
        builder.Property(p => p.Name).IsRequired().HasMaxLength(ScopeName.MaxLength);
        builder.Property(p => p.CreatedAt).IsRequired();
        builder.HasIndex(p => p.Key).IsUnique().HasDatabaseName(KeyIndexName);
    }
}

public sealed class EnvironmentConfiguration : IEntityTypeConfiguration<Environment>
{
    /// <summary>The unique index on (Project, Environment key). Named so a 23505 violation can be identified.</summary>
    internal const string KeyIndexName = "ux_environments_project_key";

    public void Configure(EntityTypeBuilder<Environment> builder)
    {
        builder.ToTable("environments");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Key).IsRequired().HasMaxLength(ScopeKey.MaxLength);
        builder.Property(e => e.Name).IsRequired().HasMaxLength(ScopeName.MaxLength);
        builder.Property(e => e.IsProduction).IsRequired();
        builder.Property(e => e.CreatedAt).IsRequired();
        builder
            .HasOne<Project>()
            .WithMany()
            .HasForeignKey(e => e.ProjectId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(e => new { e.ProjectId, e.Key }).IsUnique().HasDatabaseName(KeyIndexName);
    }
}
