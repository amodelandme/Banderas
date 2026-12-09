using System.Reflection;
using System.Xml.Linq;
using Banderas.Evaluation;
using Shouldly;

namespace Banderas.Tests.EvaluationEngine;

/// <summary>
/// The engine ships inside customer apps with the SDK (ADR-0005), so it may depend on the BCL only:
/// no other Banderas project and no NuGet package.
/// </summary>
[Trait("Category", "Unit")]
public sealed class EngineDependencyTests
{
    [Fact]
    public void Engine_AssemblyReferencesOnlyTheBcl()
    {
        AssemblyName[] references = typeof(Evaluator).Assembly.GetReferencedAssemblies();

        references.ShouldNotBeEmpty();
        references
            .Select(r => r.Name!)
            .Where(name => !name.StartsWith("System", StringComparison.Ordinal))
            .ShouldBeEmpty();
    }

    /// <summary>
    /// The compiler drops a reference whose types are never used, so the assembly check alone would miss
    /// a stray reference added to the project file.
    /// </summary>
    [Fact]
    public void Engine_ProjectFileHasNoProjectOrPackageReferences()
    {
        XDocument project = XDocument.Load(EngineProjectFile());

        project
            .Descendants()
            .Select(e => e.Name.LocalName)
            .Where(name => name is "ProjectReference" or "PackageReference")
            .ShouldBeEmpty();
    }

    private static string EngineProjectFile()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (
            directory is not null && !File.Exists(Path.Combine(directory.FullName, "Banderas.sln"))
        )
        {
            directory = directory.Parent;
        }

        directory.ShouldNotBeNull("the test runs from inside the repository");
        return Path.Combine(
            directory.FullName,
            "Banderas.Evaluation",
            "Banderas.Evaluation.csproj"
        );
    }
}
