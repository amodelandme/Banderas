using Banderas.Api.Shared;

namespace Banderas.Api.Features.HealthAnalysis;

/// <summary>
/// One Flag as the AI health analysis sees it: its definition and its config in every Environment.
/// Every operator-written string has already been through <see cref="IPromptSanitizer"/>.
/// </summary>
/// <param name="Key">The Flag Key. Each assessment names the Flag by it.</param>
/// <param name="Name">The display Name.</param>
/// <param name="Description">The description, or <see langword="null"/>.</param>
/// <param name="Tags">The tags.</param>
/// <param name="Variations">The ordered Variation menu.</param>
/// <param name="CreatedAt">UTC time the Flag was created.</param>
/// <param name="UpdatedAt">UTC time the definition last changed.</param>
/// <param name="Environments">The Flag's config in each Environment, in Environment creation order.</param>
public sealed record FlagHealthInput(
    string Key,
    string Name,
    string? Description,
    IReadOnlyList<string> Tags,
    IReadOnlyList<VariationResponse> Variations,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    IReadOnlyList<EnvironmentConfigHealthInput> Environments
);

/// <summary>A Flag's config in one Environment, as the AI health analysis sees it.</summary>
/// <param name="Environment">The Environment key.</param>
/// <param name="IsOn">Whether the Flag is on in this Environment.</param>
/// <param name="OffVariation">The key of the Variation served while the Flag is off.</param>
/// <param name="Rollout">
/// The structure of the rollout, never the document itself: no Condition value reaches the model (#161).
/// </param>
public sealed record EnvironmentConfigHealthInput(
    string Environment,
    bool IsOn,
    string OffVariation,
    RolloutSummary Rollout
);
