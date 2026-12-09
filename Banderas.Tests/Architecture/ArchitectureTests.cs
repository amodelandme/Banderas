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
    private const string PersistenceNamespace = "Banderas.Api.Infrastructure.Persistence";
    private const string DomainNamespace = "Banderas.Domain";

    private static readonly ArchAssembly ApiAssembly = typeof(BanderasDbContext).Assembly;

    private static readonly ArchUnitNET.Domain.Architecture Api = new ArchLoader()
        .LoadAssemblies(ApiAssembly, typeof(Banderas.Domain.Entities.Project).Assembly)
        .Build();

    /// <summary>Every ordered pair of feature folders, found from the namespaces in the assembly.</summary>
    public static TheoryData<string, string> FeaturePairs()
    {
        string[] features =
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
    public void FeaturePairs_FindsEveryFeatureFolder()
    {
        // Guards the discovery above: if it found nothing, the theory below would pass vacuously.
        FeaturePairs().Count.ShouldBe(4 * 3);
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

    /// <summary>Whether the type, or any generic argument of it at any depth, is a Domain type.</summary>
    private static bool MentionsDomainType(ITypeInstance<IType> type) =>
        IsDomain(type.Type) || type.GenericArguments.Any(MentionsDomainType);

    private static bool MentionsDomainType(GenericArgument argument) =>
        IsDomain(argument.Type) || argument.GenericArguments.Any(MentionsDomainType);

    private static bool IsDomain(IType type) =>
        type.Namespace.FullName == DomainNamespace
        || type.Namespace.FullName.StartsWith(DomainNamespace + ".", StringComparison.Ordinal);
}
