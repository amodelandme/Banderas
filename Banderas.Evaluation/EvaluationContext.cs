namespace Banderas.Evaluation;

/// <summary>
/// Who a Flag is evaluated for. The engine uses every value exactly as given: it never trims,
/// cleans or changes case, so the server and every SDK hash identical bytes.
/// </summary>
/// <param name="UserId">The user ID (the OpenFeature targeting key). Percentage rollouts need a non-empty one.</param>
/// <param name="Roles">The user's roles. A <c>roles</c> rollout matches them ASCII case-insensitively.</param>
public sealed record EvaluationContext(string? UserId, IReadOnlyList<string>? Roles = null)
{
    /// <summary>The roles, never <see langword="null"/>.</summary>
    public IReadOnlyList<string> Roles { get; init; } = Roles ?? [];
}
