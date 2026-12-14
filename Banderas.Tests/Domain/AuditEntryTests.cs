using System.Reflection;
using Banderas.Domain.Entities;
using Shouldly;

namespace Banderas.Tests.Domain;

/// <summary>
/// An audit entry (#125, seam 3): only the fixed actions, a required actor, a JSON object of changes, and no
/// way to change it once built.
/// </summary>
[Trait("Category", "Unit")]
public sealed class AuditEntryTests
{
    public static TheoryData<string> FixedActions =>
        [
            "project.created",
            "environment.created",
            "flag.created",
            "flag.updated",
            "flag.archived",
            "flag.config.updated",
            "flag.config.migrated",
            "sdk_key.created",
            "sdk_key.revoked",
        ];

    [Fact]
    public void AuditActions_All_IsExactlyTheFixedList()
    {
        AuditActions
            .All.Order(StringComparer.Ordinal)
            .ShouldBe([
                "environment.created",
                "flag.archived",
                "flag.config.migrated",
                "flag.config.updated",
                "flag.created",
                "flag.updated",
                "project.created",
                "sdk_key.created",
                "sdk_key.revoked",
            ]);
    }

    [Theory]
    [MemberData(nameof(FixedActions))]
    public void AuditEntry_AcceptsAFixedAction(string action)
    {
        AuditEntry entry = new("user-1", "Ada", action, "default", null, "checkout", "{}");

        entry.Action.ShouldBe(action);
        entry.ActorId.ShouldBe("user-1");
        entry.ActorName.ShouldBe("Ada");
        entry.ProjectKey.ShouldBe("default");
        entry.EnvironmentKey.ShouldBeNull();
        entry.Target.ShouldBe("checkout");
        entry.Changes.ShouldBe("{}");
        entry.OccurredAt.Kind.ShouldBe(DateTimeKind.Utc);
        entry.OccurredAt.ShouldBe(DateTime.UtcNow, TimeSpan.FromMinutes(1));
    }

    [Theory]
    [InlineData("")]
    [InlineData("flag.deleted")]
    [InlineData("Flag.Created")]
    [InlineData("flag.created ")]
    [InlineData("sdk_key.deleted")]
    public void AuditEntry_RejectsAnyOtherAction(string action)
    {
        Should.Throw<ArgumentException>(() =>
            new AuditEntry("user-1", "Ada", action, "default", null, "checkout", "{}")
        );
    }

    [Theory]
    [InlineData("", "Ada")]
    [InlineData("   ", "Ada")]
    [InlineData("user-1", "")]
    [InlineData("user-1", "  ")]
    public void AuditEntry_RequiresAnActor(string actorId, string actorName)
    {
        Should.Throw<ArgumentException>(() =>
            new AuditEntry(actorId, actorName, "flag.created", "default", null, "checkout", "{}")
        );
    }

    [Theory]
    [InlineData("")]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("{")]
    public void AuditEntry_RequiresChangesToBeAJsonObject(string changes)
    {
        Should.Throw<ArgumentException>(() =>
            new AuditEntry("user-1", "Ada", "flag.created", "default", null, "checkout", changes)
        );
    }

    [Fact]
    public void AuditEntry_HasNoPublicMutators()
    {
        Type type = typeof(AuditEntry);

        type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.SetMethod?.IsPublic == true)
            .Select(p => p.Name)
            .ShouldBeEmpty("an audit entry is append-only: no public setter or init");

        type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(m => !m.IsSpecialName)
            .Select(m => m.Name)
            .ShouldBeEmpty("an audit entry is append-only: no public method changes it");
    }
}
