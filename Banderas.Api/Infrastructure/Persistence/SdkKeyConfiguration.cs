using Banderas.Domain.Entities;
using Banderas.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Environment = Banderas.Domain.Entities.Environment;

namespace Banderas.Api.Infrastructure.Persistence;

/// <summary>
/// The <c>sdk_keys</c> table (#126): one row per key ever issued, revoked ones included. It holds the key's
/// SHA-256, never the key.
/// </summary>
public sealed class SdkKeyConfiguration : IEntityTypeConfiguration<SdkKey>
{
    /// <summary>The unique index on the hash: every request looks a key up by it.</summary>
    internal const string HashIndexName = "ux_sdk_keys_hash";

    /// <summary>The longest kind name the column holds.</summary>
    private const int KindMaxLength = 10;

    public void Configure(EntityTypeBuilder<SdkKey> builder)
    {
        builder.ToTable("sdk_keys");
        builder.HasKey(k => k.Id);
        builder.Ignore(k => k.IsActive);

        builder
            .Property(k => k.Kind)
            .IsRequired()
            .HasConversion<string>()
            .HasMaxLength(KindMaxLength);
        builder.Property(k => k.Label).HasMaxLength(SdkKeyLabel.MaxLength);
        builder.Property(k => k.Hash).IsRequired();
        builder.Property(k => k.Hint).IsRequired().HasMaxLength(SdkKeySecret.HintLength);
        builder.Property(k => k.CreatedAt).IsRequired();
        builder
            .HasOne<Environment>()
            .WithMany()
            .HasForeignKey(k => k.EnvironmentId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(k => k.Hash).IsUnique().HasDatabaseName(HashIndexName);
        // Serves both the list and the "active keys of a kind" count.
        builder.HasIndex(k => new { k.EnvironmentId, k.Kind });
    }
}
