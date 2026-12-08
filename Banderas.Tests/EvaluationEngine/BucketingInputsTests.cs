using System.Reflection;
using Banderas.Evaluation;
using Shouldly;

namespace Banderas.Tests.EvaluationEngine;

/// <summary>
/// The Environment (and the Flag Name) are deliberately not inputs to the Bucket (ADR-0006), so a
/// user is in the same Bucket in every Environment and renaming a Flag never re-sorts a rollout.
/// </summary>
[Trait("Category", "Unit")]
public sealed class BucketingInputsTests
{
    [Fact]
    public void GetBucket_TakesOnlyFlagKeySaltAndUserId()
    {
        // The frozen contract has exactly three inputs. Adding an Environment (or a Flag Name)
        // parameter would change every Bucket, so it must fail here first.
        MethodInfo[] overloads = typeof(Bucketing)
            .GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Where(method => method.Name == nameof(Bucketing.GetBucket))
            .ToArray();

        MethodInfo getBucket = overloads.ShouldHaveSingleItem();
        getBucket
            .GetParameters()
            .Select(parameter => (parameter.Name, parameter.ParameterType))
            .ShouldBe([
                ("flagKey", typeof(string)),
                ("salt", typeof(string)),
                ("userId", typeof(string)),
            ]);
    }
}
