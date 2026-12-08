using Banderas.Domain.Enums;
using Banderas.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Banderas.Infrastructure.Persistence;

/// <summary>
/// Converts StrategyConfig VO to/from the jsonb column.
/// On write: serializes RawJson.
/// On read: reconstructs with RolloutStrategy.None as a placeholder, because a
/// converter can't see the sibling StrategyType column. The Flag.StrategyConfig
/// getter replaces the placeholder with the correct ValidatedFor the first time
/// it is read. This is safe because the data was validated on write.
/// Phase 2 replaces this with a self-describing rollout document.
/// </summary>
public sealed class StrategyConfigConverter : ValueConverter<StrategyConfig, string>
{
    public StrategyConfigConverter()
        : base(config => config.RawJson, json => new StrategyConfig(RolloutStrategy.None, json)) { }
}
