using System.Collections.Frozen;

namespace Banderas.Domain.Entities;

/// <summary>
/// The fixed list of audited management actions, named <c>noun.verb</c> (#122). An <see cref="AuditEntry"/>
/// accepts no other.
/// </summary>
public static class AuditActions
{
    public const string ProjectCreated = "project.created";
    public const string EnvironmentCreated = "environment.created";
    public const string FlagCreated = "flag.created";
    public const string FlagUpdated = "flag.updated";
    public const string FlagArchived = "flag.archived";
    public const string FlagConfigUpdated = "flag.config.updated";

    /// <summary>
    /// The system converted a stored config's rollout to a newer format that serves every user the same (#160).
    /// </summary>
    public const string FlagConfigMigrated = "flag.config.migrated";
    public const string SdkKeyCreated = "sdk_key.created";
    public const string SdkKeyRevoked = "sdk_key.revoked";

    /// <summary>Every audited action.</summary>
    public static FrozenSet<string> All { get; } =
        FrozenSet.Create(
            StringComparer.Ordinal,
            ProjectCreated,
            EnvironmentCreated,
            FlagCreated,
            FlagUpdated,
            FlagArchived,
            FlagConfigUpdated,
            FlagConfigMigrated,
            SdkKeyCreated,
            SdkKeyRevoked
        );
}
