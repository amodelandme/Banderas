using System.Text.Json.Serialization;

namespace Banderas.Api.Features.Projects;

/// <summary>Creates a Project.</summary>
/// <param name="Key">Permanent key: lowercase letters, digits and hyphens, 1–50 characters.</param>
/// <param name="Name">Display Name, 1–200 characters.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CreateProjectRequest(string Key, string Name);

/// <summary>A Project as returned by the API.</summary>
/// <param name="Key">The Project's permanent key.</param>
/// <param name="Name">The Project's display Name.</param>
/// <param name="CreatedAt">UTC time the Project was created.</param>
public sealed record ProjectResponse(string Key, string Name, DateTime CreatedAt);

/// <summary>Creates an Environment inside a Project.</summary>
/// <param name="Key">Permanent key, unique in the Project: lowercase letters, digits and hyphens, 1–50 characters.</param>
/// <param name="Name">Display Name, 1–200 characters.</param>
/// <param name="IsProduction">Marks a production Environment: only an Admin can change a Flag's config there.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CreateEnvironmentRequest(string Key, string Name, bool IsProduction);

/// <summary>An Environment as returned by the API.</summary>
/// <param name="Key">The Environment's permanent key, unique in its Project.</param>
/// <param name="Name">The Environment's display Name.</param>
/// <param name="IsProduction">Whether this is a production Environment.</param>
/// <param name="CreatedAt">UTC time the Environment was created.</param>
public sealed record EnvironmentResponse(
    string Key,
    string Name,
    bool IsProduction,
    DateTime CreatedAt
);
