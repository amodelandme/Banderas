using Banderas.Domain.Entities;
using Banderas.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Banderas.Api.Infrastructure.Persistence;

/// <summary>
/// The <c>audit_entries</c> table (#125). Keys, not foreign keys, so the history outlives what it describes.
/// The <c>AddAuditEntries</c> migration adds a row trigger, <c>audit_entries_append_only</c>, that refuses every
/// update and delete; <c>TRUNCATE</c> doesn't fire it.
/// </summary>
public sealed class AuditEntryConfiguration : IEntityTypeConfiguration<AuditEntry>
{
    /// <summary>The longest action name the column holds.</summary>
    private const int ActionMaxLength = 50;

    public void Configure(EntityTypeBuilder<AuditEntry> builder)
    {
        builder.ToTable("audit_entries");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).UseIdentityAlwaysColumn();

        builder.Property(e => e.OccurredAt).IsRequired();
        builder.Property(e => e.ActorId).IsRequired();
        builder.Property(e => e.ActorName).IsRequired();
        builder.Property(e => e.Action).IsRequired().HasMaxLength(ActionMaxLength);
        builder.Property(e => e.ProjectKey).HasMaxLength(ScopeKey.MaxLength);
        builder.Property(e => e.EnvironmentKey).HasMaxLength(ScopeKey.MaxLength);
        builder
            .Property(e => e.Target)
            .HasMaxLength(Math.Max(FlagKey.MaxLength, ScopeKey.MaxLength));
        builder.Property(e => e.Changes).IsRequired().HasColumnType("jsonb");

        // Each filter ends in Id, the order and the cursor, so a filtered page is one index range scan.
        builder.HasIndex(e => new { e.ProjectKey, e.Id });
        builder.HasIndex(e => new { e.EnvironmentKey, e.Id });
        builder.HasIndex(e => new { e.Target, e.Id });
        builder.HasIndex(e => new { e.ActorId, e.Id });
        builder.HasIndex(e => e.OccurredAt);
    }
}
