using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Banderas.Application.AI;
using Banderas.Application.DTOs;
using Banderas.Application.Interfaces;
using Banderas.Domain.Entities;
using Banderas.Domain.Exceptions;
using Banderas.Domain.Interfaces;
using Environment = Banderas.Domain.Entities.Environment;

namespace Banderas.Application.Services;

/// <inheritdoc cref="IFlagHealthService"/>
public sealed class FlagHealthService : IFlagHealthService
{
    /// <summary>Keeps sanitized JSON readable in the prompt: it is never embedded in HTML.</summary>
    private static readonly JsonSerializerOptions RelaxedJson = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly IProjectRepository _projects;
    private readonly IFlagDefinitionRepository _flags;
    private readonly IAiFlagAnalyzer _analyzer;
    private readonly IPromptSanitizer _promptSanitizer;

    public FlagHealthService(
        IProjectRepository projects,
        IFlagDefinitionRepository flags,
        IAiFlagAnalyzer analyzer,
        IPromptSanitizer promptSanitizer
    )
    {
        _projects = projects;
        _flags = flags;
        _analyzer = analyzer;
        _promptSanitizer = promptSanitizer;
    }

    public async Task<ProjectHealthAnalysisResponse> AnalyzeAsync(
        string projectKey,
        ProjectHealthAnalysisRequest request,
        CancellationToken ct = default
    )
    {
        ArgumentNullException.ThrowIfNull(request);

        int threshold =
            request.StalenessThresholdDays ?? FlagHealthConstants.DefaultStalenessThresholdDays;

        Project project =
            await _projects.GetByKeyAsync(projectKey, ct)
            ?? throw new ProjectNotFoundException(projectKey);
        IReadOnlyList<Environment> environments = await _projects.GetEnvironmentsAsync(
            project.Id,
            ct
        );
        IReadOnlyList<FlagDefinition> flags = await _flags.GetAllAsync(project.Id, ct);

        // Nothing to assess, so don't call the AI: it must return an assessment for every Flag, and it
        // rejects an empty list.
        if (flags.Count == 0)
        {
            return new ProjectHealthAnalysisResponse
            {
                Summary = $"Project '{project.Key}' has no Flags to analyse.",
                Flags = [],
                AnalyzedAt = DateTimeOffset.UtcNow,
                StalenessThresholdDays = threshold,
            };
        }

        List<FlagHealthInput> inputs =
        [
            .. flags.Select(flag => ToSanitizedInput(flag, environments)),
        ];

        ProjectHealthAnalysisResponse analysis = await _analyzer.AnalyzeProjectAsync(
            inputs,
            threshold,
            ct
        );

        // The model saw sanitized Keys, and the sanitizer can change a valid Key ("disregard-cache"). Give
        // the caller back the Keys it stored. Keys match the Key pattern, so no two sanitize alike.
        Dictionary<string, string> storedKeys = inputs
            .Zip(flags)
            .ToDictionary(pair => pair.First.Key, pair => pair.Second.Key, StringComparer.Ordinal);
        return analysis with
        {
            Flags =
            [
                .. analysis.Flags.Select(a =>
                    a with
                    {
                        Key = storedKeys.GetValueOrDefault(a.Key, a.Key),
                    }
                ),
            ],
        };
    }

    /// <summary>
    /// Every operator-written string goes through the prompt sanitizer: Key, Name, description, tags,
    /// Variation keys and values, Environment keys, Off Variations and rollout JSON. Rollout JSON gets prompt
    /// sanitization only, never <c>InputSanitizer</c>. The Variation kind is enum-derived, not operator input.
    /// Variation values and rollouts are JSON, so they are sanitized string by string (see
    /// <see cref="SanitizeJson"/>).
    /// </summary>
    private FlagHealthInput ToSanitizedInput(
        FlagDefinition flag,
        IReadOnlyList<Environment> environments
    ) =>
        new(
            _promptSanitizer.Sanitize(flag.Key),
            _promptSanitizer.Sanitize(flag.Name),
            flag.Description is null ? null : _promptSanitizer.Sanitize(flag.Description),
            [.. flag.Tags.Select(_promptSanitizer.Sanitize)],
            [
                .. flag.Variations.Select(v => new VariationResponse(
                    _promptSanitizer.Sanitize(v.Key),
                    v.Kind.ToString(),
                    SanitizeJson(v.Value)
                )),
            ],
            flag.CreatedAt,
            flag.UpdatedAt,
            [
                .. environments.Join(
                    flag.Configs,
                    environment => environment.Id,
                    config => config.EnvironmentId,
                    (environment, config) =>
                        new EnvironmentConfigHealthInput(
                            _promptSanitizer.Sanitize(environment.Key),
                            config.IsOn,
                            _promptSanitizer.Sanitize(config.OffVariation),
                            SanitizeJson(config.Rollout)
                        )
                ),
            ]
        );

    /// <summary>
    /// Sanitizes a JSON document string by string: every string value and property name goes through the
    /// prompt sanitizer, and numbers, booleans and null stay as they are, since they can't carry text. The
    /// result is still the same JSON shape, and each string is capped on its own instead of the whole document
    /// being cut at the sanitizer's length limit (a rollout can be four times that). Text that isn't JSON is
    /// sanitized whole.
    /// </summary>
    private string SanitizeJson(string json)
    {
        JsonNode? node;
        try
        {
            node = JsonNode.Parse(json);
        }
        catch (JsonException)
        {
            return _promptSanitizer.Sanitize(json);
        }

        return SanitizeNode(node)?.ToJsonString(RelaxedJson) ?? "null";
    }

    private JsonNode? SanitizeNode(JsonNode? node)
    {
        switch (node)
        {
            case JsonObject jsonObject:
                JsonObject sanitizedObject = [];
                foreach (KeyValuePair<string, JsonNode?> property in jsonObject)
                {
                    // An indexer, not Add: two names that sanitize alike keep the last value, not throw.
                    sanitizedObject[_promptSanitizer.Sanitize(property.Key)] = SanitizeNode(
                        property.Value
                    );
                }

                return sanitizedObject;
            case JsonArray jsonArray:
                return new JsonArray([.. jsonArray.Select(SanitizeNode)]);
            case JsonValue value when value.GetValueKind() == JsonValueKind.String:
                return JsonValue.Create(_promptSanitizer.Sanitize(value.GetValue<string>()));
            default:
                return node?.DeepClone();
        }
    }
}
