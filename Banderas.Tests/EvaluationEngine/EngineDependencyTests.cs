using System.Reflection;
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
    public void Engine_ReferencesOnlyTheBcl()
    {
        AssemblyName[] references = typeof(Evaluator).Assembly.GetReferencedAssemblies();

        references.ShouldNotBeEmpty();
        references
            .Select(r => r.Name!)
            .Where(name => !name.StartsWith("System", StringComparison.Ordinal))
            .ShouldBeEmpty();
    }
}
