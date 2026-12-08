using Banderas.Domain.Exceptions;
using Banderas.Domain.ValueObjects;

namespace Banderas.Domain.Entities;

/// <summary>
/// The container for one application's Flags and Environments (ADR-0002). Its key is unique across the
/// installation and never changes.
/// </summary>
public sealed class Project
{
    /// <summary>The key of the Project every installation starts with.</summary>
    public const string DefaultKey = "default";

    public Guid Id { get; init; } = Guid.NewGuid();
    public string Key { get; private set; }
    public string Name { get; private set; }
    public DateTime CreatedAt { get; init; } = DateTime.UtcNow;

    /// <param name="key">Matches <see cref="ScopeKey.Pattern"/>.</param>
    /// <param name="name">Already cleaned by the caller; 1–200 characters.</param>
    /// <exception cref="BanderasValidationException">The key or Name is invalid.</exception>
    public Project(string key, string name)
    {
        Key = ScopeRules.RequireValidKey(key, "Project");
        Name = ScopeRules.RequireValidName(name, "Project");
    }

    private Project() // EF Core target
    {
        Key = string.Empty;
        Name = string.Empty;
    }
}
