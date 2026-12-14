using System.Text.Json.Nodes;
using Banderas.Domain.Entities;
using Environment = Banderas.Domain.Entities.Environment;

namespace Banderas.Api.Shared;

/// <summary>
/// Builds the <see cref="AuditEntry"/> for each audited management action, from the <see cref="Caller"/> who
/// made it (#125). In <c>Shared/</c> because the Projects and Flags features and the seeders all write
/// entries (ADR-0010). The caller adds the entry after the change succeeded, so it is saved with the change.
/// </summary>
internal static class AuditTrail
{
    /// <summary>A Project was created: its key and Name.</summary>
    public static AuditEntry ProjectCreated(Caller caller, Project project)
    {
        ArgumentNullException.ThrowIfNull(project);

        return Entry(
            caller,
            AuditActions.ProjectCreated,
            project.Key,
            environmentKey: null,
            target: project.Key,
            new AuditChanges().Created("key", project.Key).Created("name", project.Name)
        );
    }

    /// <summary>An Environment was created: its key, Name and production marker.</summary>
    public static AuditEntry EnvironmentCreated(
        Caller caller,
        string projectKey,
        Environment environment
    )
    {
        ArgumentNullException.ThrowIfNull(environment);

        return Entry(
            caller,
            AuditActions.EnvironmentCreated,
            projectKey,
            environment.Key,
            environment.Key,
            new AuditChanges()
                .Created("key", environment.Key)
                .Created("name", environment.Name)
                .Created("isProduction", environment.IsProduction)
        );
    }

    /// <summary>
    /// A Flag was created: its definition only (key, Name, description, tags, Variations), not the default
    /// configs that come with it.
    /// </summary>
    public static AuditEntry FlagCreated(Caller caller, string projectKey, FlagDefinition flag)
    {
        ArgumentNullException.ThrowIfNull(flag);

        FlagDefinitionState state = DefinitionOf(flag);
        return Entry(
            caller,
            AuditActions.FlagCreated,
            projectKey,
            environmentKey: null,
            flag.Key,
            new AuditChanges()
                .Created("key", flag.Key)
                .Created("name", state.Name)
                .Created("description", state.Description)
                .Created("tags", state.Tags)
                .Created("variations", state.Variations)
        );
    }

    /// <summary>The audited fields of a Flag's definition, to snapshot before a change.</summary>
    public static FlagDefinitionState DefinitionOf(FlagDefinition flag)
    {
        ArgumentNullException.ThrowIfNull(flag);

        return new(
            flag.Name,
            flag.Description,
            [.. flag.Tags],
            [
                .. flag.Variations.Select(v => new VariationResponse(
                    v.Key,
                    v.Kind.ToString(),
                    v.Value
                )),
            ]
        );
    }

    /// <summary>
    /// A Flag's definition was updated: the fields that differ from <paramref name="before"/>; <c>{}</c> when
    /// none do, so a no-op update still leaves its one entry.
    /// </summary>
    public static AuditEntry FlagUpdated(
        Caller caller,
        string projectKey,
        FlagDefinitionState before,
        FlagDefinition flag
    )
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(flag);

        FlagDefinitionState after = DefinitionOf(flag);
        return Entry(
            caller,
            AuditActions.FlagUpdated,
            projectKey,
            environmentKey: null,
            flag.Key,
            new AuditChanges()
                .Changed("name", before.Name, after.Name)
                .Changed("description", before.Description, after.Description)
                .Changed("tags", before.Tags, after.Tags)
                .Changed("variations", before.Variations, after.Variations)
        );
    }

    /// <summary>A Flag was archived.</summary>
    public static AuditEntry FlagArchived(Caller caller, string projectKey, string flagKey) =>
        Entry(
            caller,
            AuditActions.FlagArchived,
            projectKey,
            environmentKey: null,
            flagKey,
            new AuditChanges().Changed("isArchived", false, true)
        );

    /// <summary>The audited fields of a Flag's config in one Environment, to snapshot before a change.</summary>
    public static ConfigState ConfigOf(EnvironmentConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);

        return new(config.IsOn, config.OffVariation, config.Rollout);
    }

    /// <summary>
    /// A Flag's config in one Environment was replaced: the fields that differ, the rollout as a JSON object.
    /// </summary>
    public static AuditEntry ConfigUpdated(
        Caller caller,
        string projectKey,
        string environmentKey,
        string flagKey,
        ConfigState before,
        ConfigState after
    )
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);

        return Entry(
            caller,
            AuditActions.FlagConfigUpdated,
            projectKey,
            environmentKey,
            flagKey,
            new AuditChanges()
                .Changed("isOn", before.IsOn, after.IsOn)
                .Changed("offVariation", before.OffVariation, after.OffVariation)
                .Changed("rollout", JsonNode.Parse(before.Rollout), JsonNode.Parse(after.Rollout))
        );
    }

    /// <summary>
    /// A config's stored rollout was converted to a newer format that serves every user the same (#160): the
    /// whole rollout before and after, so the config's audit history has no gap. Nothing else changed.
    /// </summary>
    public static AuditEntry ConfigMigrated(
        Caller caller,
        string projectKey,
        string environmentKey,
        string flagKey,
        string rolloutBefore,
        string rolloutAfter
    ) =>
        Entry(
            caller,
            AuditActions.FlagConfigMigrated,
            projectKey,
            environmentKey,
            flagKey,
            new AuditChanges().Changed(
                "rollout",
                JsonNode.Parse(rolloutBefore),
                JsonNode.Parse(rolloutAfter)
            )
        );

    /// <summary>
    /// An SDK Key was created: its kind, hint and label, never the key or its hash. The target is the key's ID,
    /// the one its revoke route takes.
    /// </summary>
    public static AuditEntry SdkKeyCreated(
        Caller caller,
        string projectKey,
        string environmentKey,
        SdkKey key
    )
    {
        ArgumentNullException.ThrowIfNull(key);

        return Entry(
            caller,
            AuditActions.SdkKeyCreated,
            projectKey,
            environmentKey,
            key.Id.ToString(),
            new AuditChanges()
                .Created("kind", key.Kind.ToString())
                .Created("hint", key.Hint)
                .Created("label", key.Label)
        );
    }

    /// <summary>
    /// An SDK Key was revoked: the same kind, hint and label as its creation, each going to <c>null</c>, so the
    /// entry says which credential stopped working without a second lookup. The entry's time is the revocation's.
    /// </summary>
    public static AuditEntry SdkKeyRevoked(
        Caller caller,
        string projectKey,
        string environmentKey,
        SdkKey key
    )
    {
        ArgumentNullException.ThrowIfNull(key);

        return Entry(
            caller,
            AuditActions.SdkKeyRevoked,
            projectKey,
            environmentKey,
            key.Id.ToString(),
            new AuditChanges()
                .Removed("kind", key.Kind.ToString())
                .Removed("hint", key.Hint)
                .Removed("label", key.Label)
        );
    }

    private static AuditEntry Entry(
        Caller caller,
        string action,
        string projectKey,
        string? environmentKey,
        string target,
        AuditChanges changes
    )
    {
        ArgumentNullException.ThrowIfNull(caller);

        // The JWT's claims are input like any other (ADR-0012).
        string actorId = InputSanitizer.Clean(caller.UserId) ?? string.Empty;
        string actorName = InputSanitizer.Clean(caller.Name) is { Length: > 0 } name
            ? name
            : actorId;
        return new AuditEntry(
            actorId,
            actorName,
            action,
            projectKey,
            environmentKey,
            target,
            changes.ToJson()
        );
    }
}

/// <summary>A Flag definition's audited fields at one moment.</summary>
internal sealed record FlagDefinitionState(
    string Name,
    string? Description,
    IReadOnlyList<string> Tags,
    IReadOnlyList<VariationResponse> Variations
);

/// <summary>A Flag's config in one Environment at one moment; the rollout as stored JSON text.</summary>
internal sealed record ConfigState(bool IsOn, string OffVariation, string Rollout);
