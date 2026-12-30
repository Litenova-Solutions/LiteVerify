using System.Text.RegularExpressions;
using LiteVerify.Abstractions.Assertions;
using LiteVerify.Abstractions.Attributes;
using LiteVerify.Fixtures.Roslyn.Compilation;
using LiteVerify.Fixtures.Roslyn.Verification;
using LiteVerify.SourceGen.Discovery;
using Microsoft.CodeAnalysis;

namespace LiteVerify.Analyzers.Verify;

public sealed partial class ManifestGeneratorVerification
{
    private const string StepAssemblyIdentity = "AssemblyIdentity";
    private const string StepMethodDiscovery = "MethodDiscovery";
    private const string StepCollectedMethods = "CollectedMethods";

    private static readonly RoslynVerificationOptions DefaultOptions = new()
    {
        AssemblyName = "SampleManifestAssembly",
    };

    [Test]
    public void Generator_EmitsManifestForContractSuitesInheritanceFixturesExclusiveCaseSourceAndClock()
    {
        const string source = """
            using System;
            using System.Collections.Generic;
            using System.Threading;
            using System.Threading.Tasks;
            using LiteVerify.Abstractions.Assertions;
            using LiteVerify.Abstractions.Attributes;
            using LiteVerify.Abstractions.Determinism;
            using LiteVerify.Abstractions.Fixtures;

            namespace SampleManifestTests;

            public sealed class DatabaseFixture : ITestFixture<string>
            {
                public ValueTask InitializeAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;

                public ValueTask<FixtureLease<string>> LeaseAsync(IsolationMode isolation, CancellationToken cancellationToken) =>
                    ValueTask.FromResult(new FixtureLease<string>("db-ready", isolation, static () => ValueTask.CompletedTask));

                public ValueTask DisposeAsync() => ValueTask.CompletedTask;
            }

            public sealed class CacheFixture : ITestFixture<int>
            {
                public ValueTask InitializeAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;

                public ValueTask<FixtureLease<int>> LeaseAsync(IsolationMode isolation, CancellationToken cancellationToken) =>
                    ValueTask.FromResult(new FixtureLease<int>(7, isolation, static () => ValueTask.CompletedTask));

                public ValueTask DisposeAsync() => ValueTask.CompletedTask;
            }

            public sealed class SharedContract
            {
                [Test]
                public void ContractInvariantHolds()
                {
                    var count = 1 + 1;
                    Expect.That(count).IsEqualTo(2);
                }
            }

            [ContractSuite<SharedContract>]
            [Exclusive("shared-resource")]
            [UseFixture<DatabaseFixture>]
            [UseFixture<CacheFixture>]
            public sealed class ConcreteContractHost
            {
                [Test]
                public void MultiFixtureAndExclusiveTest(
                    FixtureLease<string> db,
                    FixtureLease<int> cache,
                    SimulatedClock clock)
                {
                    var before = clock.GetUtcNow();
                    clock.Advance(TimeSpan.FromSeconds(1));
                    var after = clock.GetUtcNow();
                    Expect.That(db.State.Length + cache.State).IsGreaterThan(0);
                    Expect.That(after > before).IsTrue();
                }
            }

            public abstract class BaseSuite
            {
                [Test]
                public void InheritedBaseTest()
                {
                    var result = 10 + 5;
                    Expect.That(result).IsEqualTo(15);
                }

                [Test]
                public virtual void OverridableTest()
                {
                    var value = 1;
                    Expect.That(value).IsEqualTo(1);
                }
            }

            public sealed class DerivedSuite : BaseSuite
            {
                [Test]
                public override void OverridableTest()
                {
                    var value = 2;
                    Expect.That(value).IsEqualTo(2);
                }

                public static IEnumerable<(int Value, string Label)> PairCases()
                {
                    yield return (1, "one");
                    yield return (2, "two");
                }

                [Test]
                [CaseSource(nameof(PairCases))]
                public void DynamicCaseTest(int value, string label)
                {
                    Expect.That(value).IsGreaterThan(0);
                    Expect.That(label.Length).IsGreaterThan(0);
                }
            }
            """;

        var summary = RoslynVerifier.VerifyGenerator(source, new VerificationManifestGenerator(), DefaultOptions);
        var generatedText = GetSingleGeneratedSource(summary);

        Expect.That(summary.GeneratorDiagnostics.Count).IsEqualTo(0);
        Expect.That(generatedText.Contains("SampleManifestTests.ConcreteContractHost.ContractInvariantHolds")).IsTrue();
        Expect.That(generatedText.Contains("SampleManifestTests.DerivedSuite.InheritedBaseTest")).IsTrue();
        Expect.That(generatedText.Contains("SampleManifestTests.DerivedSuite.OverridableTest")).IsTrue();
        Expect.That(generatedText.Contains("SampleManifestTests.BaseSuite.OverridableTest")).IsFalse();
        Expect.That(generatedText.Contains("ExclusiveResources = [\"shared-resource\"]")).IsTrue();
        Expect.That(generatedText.Contains("DatabaseFixture")).IsTrue();
        Expect.That(generatedText.Contains("CacheFixture")).IsTrue();
        Expect.That(generatedText.Contains("PairCases()")).IsTrue();
        Expect.That(generatedText.Contains("ctx.Clock")).IsTrue();
    }

    [Test]
    public void Generator_ReusesCachedIncrementalStepsOnCommentOrUnrelatedHelperEdit()
    {
        const string initialSource = """
            using LiteVerify.Abstractions.Assertions;
            using LiteVerify.Abstractions.Attributes;

            namespace IncrementalTests;

            public sealed class MathSuite
            {
                [Test]
                public void Adds()
                {
                    var sum = 2 + 2;
                    Expect.That(sum).IsEqualTo(4);
                }
            }

            public static class UnrelatedHelper
            {
                public static int Value() => 1;
            }
            """;

        const string modifiedSource = """
            using LiteVerify.Abstractions.Assertions;
            using LiteVerify.Abstractions.Attributes;

            namespace IncrementalTests;

            public sealed class MathSuite
            {
                [Test]
                public void Adds()
                {
                    var sum = 2 + 2;
                    Expect.That(sum).IsEqualTo(4);
                }
            }

            // Added comment below the test suite that does not shift method line spans.
            public static class UnrelatedHelper
            {
                public static int Value() => 2;
            }
            """;

        var summary = RoslynVerifier.VerifyGeneratorIncremental(
            initialSource,
            modifiedSource,
            new VerificationManifestGenerator(),
            DefaultOptions);

        summary.AssertStepCached(StepAssemblyIdentity);
        summary.AssertStepCached(StepMethodDiscovery);
        summary.AssertStepCached(StepCollectedMethods);
    }

    [Test]
    public void Generator_EmitsDistinctTestIdsForNestedClassesWithIdenticalSimpleNames()
    {
        const string source = """
            using LiteVerify.Abstractions.Assertions;
            using LiteVerify.Abstractions.Attributes;

            namespace NestedSuiteTests;

            public sealed class SuiteA
            {
                public sealed class Tests
                {
                    [Test]
                    public void Works()
                    {
                        Expect.That(1 + 1).IsEqualTo(2);
                    }
                }
            }

            public sealed class SuiteB
            {
                public sealed class Tests
                {
                    [Test]
                    public void Works()
                    {
                        Expect.That(2 + 2).IsEqualTo(4);
                    }
                }
            }
            """;

        var summary = RoslynVerifier.VerifyGenerator(source, new VerificationManifestGenerator(), DefaultOptions);
        var generatedText = GetSingleGeneratedSource(summary);
        var ids = ExtractTestIds(generatedText);

        Expect.That(ids.Count).IsEqualTo(2);
        Expect.That(ids.Distinct(StringComparer.Ordinal).Count()).IsEqualTo(2);
        Expect.That(ids.Any(id => id.Contains("SuiteA") && id.Contains("Tests.Works"))).IsTrue();
        Expect.That(ids.Any(id => id.Contains("SuiteB") && id.Contains("Tests.Works"))).IsTrue();
    }

    [Test]
    public void Generator_DiscoversOverloadedMethodsWithDistinctTestIdsAndEcmaParameterNames()
    {
        const string source = """
            using System.Threading;
            using System.Threading.Tasks;
            using LiteVerify.Abstractions.Assertions;
            using LiteVerify.Abstractions.Attributes;
            using LiteVerify.Abstractions.Fixtures;

            namespace OverloadTests;

            public sealed class PayloadA;
            public sealed class PayloadB;

            public sealed class FixtureA : ITestFixture<PayloadA>
            {
                public ValueTask InitializeAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;

                public ValueTask<FixtureLease<PayloadA>> LeaseAsync(IsolationMode isolation, CancellationToken cancellationToken) =>
                    ValueTask.FromResult(new FixtureLease<PayloadA>(new PayloadA(), isolation, static () => ValueTask.CompletedTask));

                public ValueTask DisposeAsync() => ValueTask.CompletedTask;
            }

            public sealed class FixtureB : ITestFixture<PayloadB>
            {
                public ValueTask InitializeAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;

                public ValueTask<FixtureLease<PayloadB>> LeaseAsync(IsolationMode isolation, CancellationToken cancellationToken) =>
                    ValueTask.FromResult(new FixtureLease<PayloadB>(new PayloadB(), isolation, static () => ValueTask.CompletedTask));

                public ValueTask DisposeAsync() => ValueTask.CompletedTask;
            }

            public sealed class OverloadSuite
            {
                [Test]
                [Case(1)]
                public void Check(int value)
                {
                    Expect.That(value).IsEqualTo(1);
                }

                [Test]
                [Case("ok")]
                public void Check(string value)
                {
                    Expect.That(value.Length).IsGreaterThan(0);
                }

                [Test]
                [Case(new int[] { 1, 2 })]
                public void Check(int[] values)
                {
                    Expect.That(values.Length).IsEqualTo(2);
                }

                [Test]
                [Case((object)new string[] { "a", "b" })]
                public void Check(string[] values)
                {
                    Expect.That(values.Length).IsEqualTo(2);
                }

                [Test]
                [UseFixture<FixtureA>]
                public void Check(FixtureLease<PayloadA> lease)
                {
                    Expect.That(lease.State).IsNotNull();
                }

                [Test]
                [UseFixture<FixtureB>]
                public void Check(FixtureLease<PayloadB> lease)
                {
                    Expect.That(lease.State).IsNotNull();
                }
            }
            """;

        var summary = RoslynVerifier.VerifyGenerator(source, new VerificationManifestGenerator(), DefaultOptions);
        var generatedText = GetSingleGeneratedSource(summary);
        var ids = ExtractTestIds(generatedText);

        Expect.That(ids.Count).IsEqualTo(6);
        Expect.That(ids.Distinct(StringComparer.Ordinal).Count()).IsEqualTo(6);
        Expect.That(generatedText.Contains("System.Int32[]")).IsTrue();
        Expect.That(generatedText.Contains("System.String[]")).IsTrue();
        Expect.That(generatedText.Contains("OverloadTests.PayloadA")).IsTrue();
        Expect.That(generatedText.Contains("OverloadTests.PayloadB")).IsTrue();
    }

    [Test]
    public void Generator_SkipsFileLocalPrivateSuitesAndPrivateCaseSourceWithoutUncompilableCode()
    {
        const string source = """
            using System.Collections.Generic;
            using LiteVerify.Abstractions.Assertions;
            using LiteVerify.Abstractions.Attributes;

            namespace VisibilityTests;

            file sealed class FileLocalSuite
            {
                [Test]
                public void ShouldNotEmit()
                {
                    Expect.That(1 + 1).IsEqualTo(2);
                }
            }

            public sealed class OuterSuite
            {
                private sealed class PrivateNestedSuite
                {
                    [Test]
                    public void ShouldNotEmit()
                    {
                        Expect.That(1 + 1).IsEqualTo(2);
                    }
                }

                private static IEnumerable<int> PrivateCases()
                {
                    yield return 1;
                }

                [Test]
                [CaseSource(nameof(PrivateCases))]
                public void UsesPrivateCaseSource(int value)
                {
                    Expect.That(value).IsEqualTo(1);
                }

                [Test]
                public void VisibleTest()
                {
                    Expect.That(2 + 2).IsEqualTo(4);
                }
            }
            """;

        var summary = RoslynVerifier.VerifyGenerator(source, new VerificationManifestGenerator(), DefaultOptions);
        var generatedText = GetSingleGeneratedSource(summary);

        Expect.That(generatedText.Contains("FileLocalSuite")).IsFalse();
        Expect.That(generatedText.Contains("PrivateNestedSuite")).IsFalse();
        Expect.That(generatedText.Contains("PrivateCases()")).IsFalse();
        Expect.That(generatedText.Contains("VisibilityTests.OuterSuite.VisibleTest")).IsTrue();
    }

    [Test]
    public void Generator_EmitsCompilableCharEscapesAndNonFiniteDoubleLiterals()
    {
        const string source = """
            using LiteVerify.Abstractions.Assertions;
            using LiteVerify.Abstractions.Attributes;

            namespace LiteralTests;

            public sealed class SpecialLiteralSuite
            {
                [Test]
                [Case('\n')]
                [Case('\t')]
                [Case('\0')]
                public void CharEscapes(char ch)
                {
                    Expect.That(ch >= '\0').IsTrue();
                }

                [Test]
                [Case(double.NaN)]
                [Case(double.PositiveInfinity)]
                [Case(double.NegativeInfinity)]
                public void NonFiniteDoubles(double value)
                {
                    Expect.That(double.IsFinite(value)).IsFalse();
                }
            }
            """;

        var summary = RoslynVerifier.VerifyGenerator(source, new VerificationManifestGenerator(), DefaultOptions);
        var generatedText = GetSingleGeneratedSource(summary);

        Expect.That(generatedText.Contains("global::System.Double.NaN")).IsTrue();
        Expect.That(generatedText.Contains("global::System.Double.PositiveInfinity")).IsTrue();
        Expect.That(generatedText.Contains("global::System.Double.NegativeInfinity")).IsTrue();
    }

    [Test]
    public void Generator_ClassifiesNullableParametersAsCaseValuesNotServices()
    {
        const string source = """
            using LiteVerify.Abstractions.Assertions;
            using LiteVerify.Abstractions.Attributes;

            namespace NullableCaseTests;

            public enum SampleMode
            {
                Fast = 0,
                Slow = 1,
            }

            public sealed class NullableSuite
            {
                [Test]
                [Case(null, null, null)]
                [Case(5, true, SampleMode.Slow)]
                public void AcceptsNullables(int? count, bool? flag, SampleMode? mode)
                {
                    Expect.That(count is null or 5).IsTrue();
                    Expect.That(flag is null or true).IsTrue();
                    Expect.That(mode is null or SampleMode.Slow).IsTrue();
                }
            }
            """;

        var summary = RoslynVerifier.VerifyGenerator(source, new VerificationManifestGenerator(), DefaultOptions);
        var generatedText = GetSingleGeneratedSource(summary);

        Expect.That(generatedText.Contains("GetRequiredService")).IsFalse();
        Expect.That(ExtractTestIds(generatedText).Count).IsEqualTo(2);
    }

    [Test]
    public void Generator_EmitsValidCallsForOptionalParametersAndParamsArrays()
    {
        const string source = """
            using LiteVerify.Abstractions.Assertions;
            using LiteVerify.Abstractions.Attributes;

            namespace ParamsAndOptionalTests;

            public sealed class ParameterShapeSuite
            {
                [Test]
                [Case(1)]
                [Case(2, "custom")]
                public void WithOptional(int count, string label = "default")
                {
                    Expect.That(count).IsGreaterThan(0);
                    Expect.That(label.Length).IsGreaterThan(0);
                }

                [Test]
                [Case]
                [Case(1, 2, 3)]
                public void WithParams(params int[] values)
                {
                    Expect.That(values.Length).IsAtLeast(0);
                }
            }
            """;

        var summary = RoslynVerifier.VerifyGenerator(source, new VerificationManifestGenerator(), DefaultOptions);
        var generatedText = GetSingleGeneratedSource(summary);

        Expect.That(ExtractTestIds(generatedText).Count).IsEqualTo(4);
        Expect.That(generatedText.Contains("global::System.Array.Empty<int>()")).IsTrue();
        Expect.That(generatedText.Contains("new int[]")).IsTrue();
    }

    [Test]
    public void Generator_EmitsDescriptorsOnceForPartialClasses()
    {
        const string part1 = """
            using LiteVerify.Abstractions.Assertions;
            using LiteVerify.Abstractions.Attributes;

            namespace PartialTests;

            public sealed partial class PartialSuite
            {
                [Test]
                public void FirstPartTest()
                {
                    Expect.That(1 + 1).IsEqualTo(2);
                }
            }
            """;

        const string part2 = """
            using LiteVerify.Abstractions.Assertions;
            using LiteVerify.Abstractions.Attributes;

            namespace PartialTests;

            public sealed partial class PartialSuite
            {
                [Test]
                public void SecondPartTest()
                {
                    Expect.That(2 + 2).IsEqualTo(4);
                }
            }
            """;

        var summary = RoslynVerifier.VerifyGenerator(
            [
                new RoslynSourceFile { Path = "PartialSuite.Part1.cs", Content = part1 },
                new RoslynSourceFile { Path = "PartialSuite.Part2.cs", Content = part2 },
            ],
            new VerificationManifestGenerator(),
            DefaultOptions);

        var ids = ExtractTestIds(GetSingleGeneratedSource(summary));
        Expect.That(ids.Count).IsEqualTo(2);
        Expect.That(ids.Distinct(StringComparer.Ordinal).Count()).IsEqualTo(2);
    }

    [Test]
    public void Generator_EmitsNonAsyncValueTaskCompletedTaskLambdaForSynchronousVoidTests()
    {
        const string source = """
            using LiteVerify.Abstractions.Assertions;
            using LiteVerify.Abstractions.Attributes;

            namespace SyncLambdaTests;

            public sealed class SyncSuite
            {
                [Test]
                public void RunsSynchronously()
                {
                    Expect.That(2 + 2).IsEqualTo(4);
                }
            }
            """;

        var summary = RoslynVerifier.VerifyGenerator(source, new VerificationManifestGenerator(), DefaultOptions);
        var generatedText = GetSingleGeneratedSource(summary);

        Expect.That(generatedText.Contains("InvokeAsync = static ctx =>")).IsTrue();
        Expect.That(generatedText.Contains("async ctx =>")).IsFalse();
        Expect.That(generatedText.Contains("return global::System.Threading.Tasks.ValueTask.CompletedTask;")).IsTrue();
    }

    [Test]
    public void Generator_EmitsPragmaDisableForObsoleteAndXmlDocsAndCompilesObsoleteSuiteCleanly()
    {
        const string source = """
            using System;
            using LiteVerify.Abstractions.Assertions;
            using LiteVerify.Abstractions.Attributes;

            namespace ObsoleteTests;

            [Obsolete("Legacy suite kept for compatibility.")]
            public sealed class LegacySuite
            {
                [Test]
                public void StillRuns()
                {
                    Expect.That(1 + 1).IsEqualTo(2);
                }
            }
            """;

        var summary = RoslynVerifier.VerifyGenerator(source, new VerificationManifestGenerator(), DefaultOptions);
        var generatedText = GetSingleGeneratedSource(summary);

        Expect.That(generatedText.Contains("#pragma warning disable CS0618, CS0612, CS1591")).IsTrue();
        Expect.That(summary.CompilationDiagnostics.Any(d => d.Severity == DiagnosticSeverity.Error)).IsFalse();
    }

    private static string GetSingleGeneratedSource(GeneratorRunSummary summary)
    {
        Expect.That(summary.GeneratedSources.Count).IsEqualTo(1);
        return summary.GeneratedSources.Values.Single();
    }

    private static List<string> ExtractTestIds(string generatedText)
    {
        var matches = TestIdRegex().Matches(generatedText);
        var ids = new List<string>(matches.Count);
        foreach (Match match in matches)
        {
            ids.Add(match.Groups[1].Value);
        }

        return ids;
    }

    [GeneratedRegex(@"Id = new TestId\(""([^""]+)""\)")]
    private static partial Regex TestIdRegex();
}
