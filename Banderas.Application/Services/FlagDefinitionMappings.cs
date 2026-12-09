using System.Text.Json;
using Banderas.Application.DTOs;
using Banderas.Domain.Entities;
using Environment = Banderas.Domain.Entities.Environment;

namespace Banderas.Application.Services;

/// <summary>Maps a Flag and its configs to response DTOs, for <see cref="FlagService"/> and <see cref="FlagConfigService"/>.</summary>
internal static class FlagDefinitionMappings
{
    /// <summary>The Flag with its config in each Environment, in Environment order.</summary>
    public static FlagDefinitionResponse ToResponse(
        FlagDefinition flag,
        IReadOnlyList<Environment> environments
    ) =>
        new(
            flag.Key,
            flag.Name,
            flag.Description,
            flag.Tags,
            [.. flag.Variations.Select(v => v.ToResponse())],
            flag.Salt,
            flag.CreatedAt,
            flag.UpdatedAt,
            [
                .. environments.Join(
                    flag.Configs,
                    environment => environment.Id,
                    config => config.EnvironmentId,
                    (environment, config) => ToResponse(config, environment.Key)
                ),
            ]
        );

    public static EnvironmentConfigResponse ToResponse(
        EnvironmentConfig config,
        string environmentKey
    )
    {
        using JsonDocument rollout = JsonDocument.Parse(config.Rollout);
        return new(environmentKey, config.IsOn, config.OffVariation, rollout.RootElement.Clone());
    }
}
