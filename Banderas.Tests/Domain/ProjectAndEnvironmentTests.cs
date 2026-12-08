using Banderas.Domain.Entities;
using Banderas.Domain.Exceptions;
using Shouldly;
using Environment = Banderas.Domain.Entities.Environment;

namespace Banderas.Tests.Domain;

/// <summary>Key and Name rules for Projects and Environments (spec #84, seam 3).</summary>
[Trait("Category", "Unit")]
public sealed class ProjectAndEnvironmentTests
{
    public static TheoryData<string> ValidKeys =>
        ["default", "a", "0", "production-eu", "team-42", "a" + new string('b', 49)];

    public static TheoryData<string> InvalidKeys =>
        [
            "",
            "-leading-hyphen",
            "Upper",
            "has.dot",
            "has_underscore",
            "has space",
            " default",
            "a" + new string('b', 50), // 51 characters
        ];

    [Theory]
    [MemberData(nameof(ValidKeys))]
    public void Project_AcceptsAValidKey(string key)
    {
        new Project(key, "Name").Key.ShouldBe(key);
    }

    [Theory]
    [MemberData(nameof(InvalidKeys))]
    public void Project_RejectsAnInvalidKey(string key)
    {
        Should.Throw<BanderasValidationException>(() => new Project(key, "Name"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Project_RejectsAnEmptyName(string name)
    {
        Should.Throw<BanderasValidationException>(() => new Project("web", name));
    }

    [Fact]
    public void Project_AcceptsNamesUpTo200Characters()
    {
        new Project("web", new string('n', 200)).Name.Length.ShouldBe(200);
        Should.Throw<BanderasValidationException>(() => new Project("web", new string('n', 201)));
    }

    [Theory]
    [MemberData(nameof(ValidKeys))]
    public void Environment_AcceptsAValidKey(string key)
    {
        new Environment(new Project("web", "Web"), key, "Name", isProduction: false).Key.ShouldBe(
            key
        );
    }

    [Theory]
    [MemberData(nameof(InvalidKeys))]
    public void Environment_RejectsAnInvalidKey(string key)
    {
        Should.Throw<BanderasValidationException>(() =>
            new Environment(new Project("web", "Web"), key, "Name", isProduction: false)
        );
    }

    [Fact]
    public void Environment_AcceptsNamesUpTo200Characters()
    {
        Project project = new("web", "Web");

        new Environment(project, "staging", new string('n', 200), false).Name.Length.ShouldBe(200);
        Should.Throw<BanderasValidationException>(() =>
            new Environment(project, "staging", new string('n', 201), false)
        );
        Should.Throw<BanderasValidationException>(() =>
            new Environment(project, "staging", " ", false)
        );
    }

    [Fact]
    public void Environment_BelongsToItsProjectAndKeepsTheProductionMarker()
    {
        Project project = new("web", "Web");

        Environment environment = new(project, "production", "Production", isProduction: true);

        environment.ProjectId.ShouldBe(project.Id);
        environment.IsProduction.ShouldBeTrue();
        environment.Name.ShouldBe("Production");
    }
}
