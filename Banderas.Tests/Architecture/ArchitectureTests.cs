using ArchUnitNET.Domain;
using ArchUnitNET.Fluent;
using ArchUnitNET.Loader;
using ArchUnitNET.xUnit;
using Banderas.Api.Infrastructure.Persistence;
using Shouldly;
using static ArchUnitNET.Fluent.ArchRuleDefinition;
using ArchAssembly = System.Reflection.Assembly;

namespace Banderas.Tests.Architecture;

/// <summary>
/// The boundaries <c>Banderas.Api</c>'s folders keep now that they share one project (ADR-0010). Each rule
/// was seen to fail on a deliberate violation before it was committed.
/// </summary>
public sealed class ArchitectureTests
{
    private const string FeaturesNamespace = "Banderas.Api.Features";
    private const string InfrastructureNamespace = "Banderas.Api.Infrastructure";
    private const string PersistenceNamespace = "Banderas.Api.Infrastructure.Persistence";
    private const string SharedNamespace = "Banderas.Api.Shared";
    private const string DomainNamespace = "Banderas.Domain";

    private static readonly ArchAssembly ApiAssembly = typeof(BanderasDbContext).Assembly;

    private static readonly ArchUnitNET.Domain.Architecture Api = new ArchLoader()
        .LoadAssemblies(ApiAssembly, typeof(Banderas.Domain.Entities.Project).Assembly)
        .Build();

    /// <summary>The feature folders, found from the namespaces in the assembly.</summary>
    private static string[] Features() =>
        [
            .. ApiAssembly
                .GetTypes()
                .Select(t => t.Namespace)
                .OfType<string>()
                .Where(ns => ns.StartsWith(FeaturesNamespace + ".", StringComparison.Ordinal))
                .Select(ns => ns.Split('.')[3])
                .Distinct()
                .Order(StringComparer.Ordinal),
        ];

    /// <summary>Every ordered pair of feature folders.</summary>
    public static TheoryData<string, string> FeaturePairs()
    {
        string[] features = Features();
        TheoryData<string, string> pairs = new();
        foreach (string from in features)
        {
            foreach (string to in features.Where(f => f != from))
            {
                pairs.Add(from, to);
            }
        }

        return pairs;
    }

    [Fact]
    public void Features_FindsTheKnownFeatureFolders()
    {
        // Guards the discovery above: if it missed a folder, the theory below would skip it silently.
        // A new feature folder is picked up without editing this list.
        string[] known = ["Flags", "HealthAnalysis", "Projects", "RemoteEvaluation"];
        known.ShouldBeSubsetOf(Features());
    }

    [Theory]
    [MemberData(nameof(FeaturePairs))]
    public void Feature_DoesNotDependOnAnotherFeature(string feature, string otherFeature)
    {
        IArchRule rule = Types()
            .That()
            .ResideInNamespaceOrBelow($"{FeaturesNamespace}.{feature}")
            .Should()
            .NotDependOnAnyTypesThat()
            .ResideInNamespaceOrBelow($"{FeaturesNamespace}.{otherFeature}")
            .Because("a class two features use belongs in Shared/ (ADR-0010)");

        rule.Check(Api);
    }

    [Theory]
    [InlineData(InfrastructureNamespace)]
    [InlineData(SharedNamespace)]
    public void InfrastructureAndShared_DoNotDependOnFeatures(string layer)
    {
        // Program.cs, the composition root, lives in the global namespace and may reference features.
        // The rule reads IL, so it cannot see a type used only in nameof(...), which compiles to a string:
        // InfrastructureAndShared_SourceDoesNotNameFeatures covers that.
        IArchRule rule = Types()
            .That()
            .ResideInNamespaceOrBelow(layer)
            .Should()
            .NotDependOnAnyTypesThat()
            .ResideInNamespaceOrBelow(FeaturesNamespace)
            .Because(
                "features build on Infrastructure and Shared, never the reverse: a feature registers "
                    + "its own handlers, transformers and filters (ADR-0010)"
            );

        rule.Check(Api);
    }

    [Theory]
    [InlineData("Infrastructure")]
    [InlineData("Shared")]
    public void InfrastructureAndShared_SourceDoesNotNameFeatures(string folder)
    {
        // Backs up the rule above, which reads IL: a type used only in nameof(...) leaves no reference
        // there, but its namespace is still in the source (a using, or a fully qualified name).
        string root = Path.Combine(SolutionDirectory(), "Banderas.Api", folder);
        string[] offenders =
        [
            .. Directory
                .EnumerateFiles(root, "*.cs", SearchOption.AllDirectories)
                .SelectMany(file =>
                    File.ReadLines(file)
                        .Select((line, index) => (line, number: index + 1))
                        .Where(l => l.line.Contains(FeaturesNamespace, StringComparison.Ordinal))
                        .Select(l =>
                            $"{Path.GetRelativePath(root, file)}:{l.number}: {l.line.Trim()}"
                        )
                ),
        ];

        offenders.ShouldBeEmpty(
            $"{folder}/ must not name a feature: features build on it, never the reverse (ADR-0010)"
        );
    }

    [Fact]
    public void OnlyPersistence_DependsOnTheDbContext()
    {
        IArchRule rule = Types()
            .That()
            .AreNot(typeof(BanderasDbContext))
            .And()
            .DoNotResideInNamespaceOrBelow(PersistenceNamespace)
            .Should()
            .NotDependOnAny(typeof(BanderasDbContext))
            .Because("features reach the database through the repositories (ADR-0010)");

        rule.Check(Api);
    }

    [Fact]
    public void ControllerActions_DoNotReturnDomainTypes()
    {
        IArchRule rule = MethodMembers()
            .That()
            .ArePublic()
            .And()
            .AreDeclaredIn(
                Classes().That().AreAssignableTo(typeof(Microsoft.AspNetCore.Mvc.ControllerBase))
            )
            .And()
            .AreNoConstructors()
            .Should()
            .FollowCustomCondition(
                action => !MentionsDomainType(action.ReturnTypeInstance),
                "not return a Banderas.Domain type",
                "returns a Banderas.Domain type"
            )
            .Because("controllers speak only in DTOs");

        rule.Check(Api);
    }

    /// <summary>The repository root: the nearest folder above the test binaries with <c>Banderas.sln</c>.</summary>
    private static string SolutionDirectory()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (
            directory is not null && !File.Exists(Path.Combine(directory.FullName, "Banderas.sln"))
        )
        {
            directory = directory.Parent;
        }

        directory.ShouldNotBeNull("the test runs from inside the repository");
        return directory.FullName;
    }

    /// <summary>Whether the type, or any generic argument of it at any depth, is a Domain type.</summary>
    private static bool MentionsDomainType(ITypeInstance<IType> type) =>
        IsDomain(type.Type) || type.GenericArguments.Any(MentionsDomainType);

    private static bool MentionsDomainType(GenericArgument argument) =>
        IsDomain(argument.Type) || argument.GenericArguments.Any(MentionsDomainType);

    private static bool IsDomain(IType type) =>
        type.Namespace.FullName == DomainNamespace
        || type.Namespace.FullName.StartsWith(DomainNamespace + ".", StringComparison.Ordinal);
}
