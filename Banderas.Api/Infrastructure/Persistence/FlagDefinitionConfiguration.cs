using Banderas.Domain.Entities;
using Banderas.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Environment = Banderas.Domain.Entities.Environment;

namespace Banderas.Api.Infrastructure.Persistence;

public sealed class FlagDefinitionConfiguration : IEntityTypeConfiguration<FlagDefinition>
{
    /// <summary>
    /// The plain (non-partial) unique index on (Project, Flag Key). It includes archived rows, so an
    /// archived Key stays taken. Named so a 23505 violation can be identified.
    /// </summary>
    internal const string KeyIndexName = "ux_flag_definitions_project_key";

    /// <summary>Shadow property: <see langword="true"/> on the demo Flags <c>DatabaseSeeder</c> created.</summary>
    internal const string IsSeededProperty = "IsSeeded";

    public void Configure(EntityTypeBuilder<FlagDefinition> builder)
    {
        builder.ToTable("flag_definitions");
        builder.HasKey(f => f.Id);
        builder.Property(f => f.Id).ValueGeneratedNever();

        builder.Property(f => f.Key).IsRequired().HasMaxLength(FlagKey.MaxLength);
        builder.Property(f => f.Name).IsRequired().HasMaxLength(FlagName.MaxLength);
        builder
            .Property(f => f.Description)
            .HasMaxLength(FlagDescription.MaxLength)
            .IsRequired(false);
        builder
            .Property(f => f.Tags)
            .IsRequired()
            .HasColumnType("jsonb")
            .HasConversion(new TagListConverter());
        builder
            .Property(f => f.Variations)
            .IsRequired()
            .HasColumnType("jsonb")
            .HasConversion(new VariationListConverter());
        builder.Property(f => f.Salt).IsRequired().HasMaxLength(FlagSalt.Length).IsFixedLength();
        builder.Property(f => f.IsArchived).IsRequired();
        builder.Property(f => f.ArchivedAt).IsRequired(false);
        builder.Property(f => f.CreatedAt).IsRequired();
        builder.Property(f => f.UpdatedAt).IsRequired();
        builder.Property(f => f.Version).IsRowVersion();

        // Provenance for SEED_RESET, kept out of the domain (DatabaseSeeder).
        builder.Property<bool>(IsSeededProperty).IsRequired().HasDefaultValue(false);

        builder
            .HasOne<Project>()
            .WithMany()
            .HasForeignKey(f => f.ProjectId)
            .OnDelete(DeleteBehavior.Restrict);

        builder
            .HasMany(f => f.Configs)
            .WithOne()
            .HasForeignKey(c => c.FlagDefinitionId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(f => f.Configs).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasIndex(f => new { f.ProjectId, f.Key }).IsUnique().HasDatabaseName(KeyIndexName);
    }
}

public sealed class EnvironmentConfigConfiguration : IEntityTypeConfiguration<EnvironmentConfig>
{
    /// <summary>The unique index on (flag definition, Environment). Named so a 23505 violation can be identified.</summary>
    internal const string EnvironmentIndexName = "ux_environment_configs_flag_environment";

    public void Configure(EntityTypeBuilder<EnvironmentConfig> builder)
    {
        builder.ToTable("environment_configs");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();

        builder.Property(c => c.IsOn).IsRequired();
        builder.Property(c => c.OffVariation).IsRequired().HasMaxLength(Variation.MaxKeyLength);
        builder.Property(c => c.Rollout).IsRequired().HasColumnType("jsonb");
        builder.Property(c => c.Version).IsRowVersion();

        builder
            .HasOne<Environment>()
            .WithMany()
            .HasForeignKey(c => c.EnvironmentId)
            .OnDelete(DeleteBehavior.Restrict);

        builder
            .HasIndex(c => new { c.FlagDefinitionId, c.EnvironmentId })
            .IsUnique()
            .HasDatabaseName(EnvironmentIndexName);
    }
}
