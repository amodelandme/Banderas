using Banderas.Domain.Exceptions;
using Banderas.Domain.ValueObjects;

namespace Banderas.Domain.Entities;

/// <summary>
/// A deployment target within a Project, such as Development or Production-EU. Its key is unique
/// within its Project and never changes.
/// </summary>
public sealed class Environment
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid ProjectId { get; private set; }
    public string Key { get; private set; }
    public string Name { get; private set; }

    /// <summary>Marks a production Environment. Stored and returned only until Phase 3 permissions.</summary>
    public bool IsProduction { get; private set; }

    public DateTime CreatedAt { get; init; } = DateTime.UtcNow;

    /// <param name="project">The Project the Environment belongs to.</param>
    /// <param name="key">Matches <see cref="ScopeKey.Pattern"/>.</param>
    /// <param name="name">Already cleaned by the caller; 1–200 characters.</param>
    /// <param name="isProduction">Whether this is a production Environment.</param>
    /// <exception cref="BanderasValidationException">The key or Name is invalid.</exception>
    public Environment(Project project, string key, string name, bool isProduction)
    {
        ArgumentNullException.ThrowIfNull(project);

        ProjectId = project.Id;
        Key = ScopeRules.RequireValidKey(key, "Environment");
        Name = ScopeRules.RequireValidName(name, "Environment");
        IsProduction = isProduction;
    }

    private Environment() // EF Core target
    {
        Key = string.Empty;
        Name = string.Empty;
    }
}
