using System.Text.Json;

namespace Banderas.Domain.Entities;

/// <summary>
/// How a Flag behaves in one Environment: on or off, the Off Variation, and the rollout document.
/// Exactly one exists for each pair of non-archived flag definition and Environment. Created only by
/// <see cref="FlagDefinition"/>, with safe defaults.
/// </summary>
public sealed class EnvironmentConfig
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid FlagDefinitionId { get; private set; }
    public Guid EnvironmentId { get; private set; }

    /// <summary>Whether the Flag is turned on in this Environment.</summary>
    public bool IsOn { get; private set; }

    /// <summary>The key of the Variation served while the Flag is off.</summary>
    public string OffVariation { get; private set; }

    /// <summary>
    /// The rollout as the engine's JSON document (a <c>type</c> discriminator and its fields). Validated,
    /// never sanitized.
    /// </summary>
    public string Rollout { get; private set; }

    /// <summary>Optimistic-concurrency token (Postgres <c>xmin</c>).</summary>
    public uint Version { get; private set; }

    /// <summary>
    /// A config that starts off, with <paramref name="firstVariation"/> as its Off Variation and a
    /// <c>rules</c> rollout with no Rules whose Fallthrough serves it, so creating it changes nothing any user
    /// sees.
    /// </summary>
    internal EnvironmentConfig(Guid flagDefinitionId, Guid environmentId, string firstVariation)
    {
        FlagDefinitionId = flagDefinitionId;
        EnvironmentId = environmentId;
        IsOn = false;
        OffVariation = firstVariation;
        Rollout = FallthroughOnly(firstVariation);
    }

    /// <summary>Replaces the whole config. <see cref="FlagDefinition.Configure"/> checks it against the menu first.</summary>
    internal void Replace(bool isOn, string offVariation, string rollout)
    {
        IsOn = isOn;
        OffVariation = offVariation;
        Rollout = rollout;
    }

    private EnvironmentConfig() // EF Core target
    {
        OffVariation = string.Empty;
        Rollout = string.Empty;
    }

    /// <summary>
    /// <c>{"type":"rules","rules":[],"fallthrough":{"variation":…}}</c>: the engine's canonical form, written
    /// here because the Domain references no engine.
    /// </summary>
    private static string FallthroughOnly(string variation)
    {
        using MemoryStream stream = new();
        using (Utf8JsonWriter writer = new(stream))
        {
            writer.WriteStartObject();
            writer.WriteString("type", "rules");
            writer.WriteStartArray("rules");
            writer.WriteEndArray();
            writer.WriteStartObject("fallthrough");
            writer.WriteString("variation", variation);
            writer.WriteEndObject();
            writer.WriteEndObject();
        }

        return System.Text.Encoding.UTF8.GetString(stream.ToArray());
    }
}
