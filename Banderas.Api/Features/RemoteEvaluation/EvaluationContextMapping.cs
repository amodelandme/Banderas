using Banderas.Evaluation;

namespace Banderas.Api.Features.RemoteEvaluation;

/// <summary>Maps a validated evaluate request to the engine's context, every value exactly as sent.</summary>
internal static class EvaluationContextMapping
{
    /// <summary>
    /// The engine's context for <paramref name="request"/>. <see cref="EvaluateFlagRequestValidator"/> has
    /// already accepted every Attribute with <see cref="AttributeValue.TryFromJson"/>, the same reader used here.
    /// </summary>
    /// <exception cref="InvalidOperationException">An Attribute the validator should have rejected.</exception>
    public static EvaluationContext ToContext(this EvaluateFlagRequest request) =>
        new(request.UserId, request.Roles)
        {
            Attributes = request.Attributes?.ToDictionary(
                attribute => attribute.Key,
                attribute =>
                    AttributeValue.TryFromJson(attribute.Value, out AttributeValue? value)
                        ? value
                        : throw new InvalidOperationException(
                            $"EvaluateFlagRequestValidator let Attribute '{attribute.Key}' through unreadable."
                        ),
                StringComparer.Ordinal
            ),
        };
}
