using LiteVerify.Abstractions.Assertions;
using LiteVerify.Abstractions.Attributes;
using LiteVerify.Execution;
using LiteVerify.Simulation;
using LiteVerify.SourceGen.Discovery;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace LiteVerify.Analyzers.Verify;

public sealed class ManifestGeneratorVerification
{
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

        var compilation = CreateCompilation("SampleManifestAssembly", source);
        var generator = new VerificationManifestGenerator();
        var driver = CSharpGeneratorDriver.Create(generator);

        driver = (CSharpGeneratorDriver)driver.RunGeneratorsAndUpdateCompilation(
            compilation,
            out var outputCompilation,
            out var generatorDiagnostics);

        Expect.That(generatorDiagnostics.Length).IsEqualTo(0);

        var compilationIssues = outputCompilation
            .GetDiagnostics()
            .Where(d => d.Severity >= DiagnosticSeverity.Warning)
            .ToArray();
        Expect.That(compilationIssues.Length).IsEqualTo(0);

        var runResult = driver.GetRunResult();
        Expect.That(runResult.GeneratedTrees.Length).IsEqualTo(1);

        var generatedText = runResult.GeneratedTrees[0].GetText().ToString();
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

    private static CSharpCompilation CreateCompilation(string assemblyName, string source)
    {
        var syntaxTree = CSharpSyntaxTree.ParseText(source);
        var references = new List<MetadataReference>
        {
            MetadataReference.CreateFromFile(typeof(object).Assembly.Location),
            MetadataReference.CreateFromFile(typeof(Task).Assembly.Location),
            MetadataReference.CreateFromFile(typeof(Enumerable).Assembly.Location),
            MetadataReference.CreateFromFile(typeof(Expect).Assembly.Location),
            MetadataReference.CreateFromFile(typeof(StateMachine<>).Assembly.Location),
            MetadataReference.CreateFromFile(typeof(VerificationReportWriter).Assembly.Location),
        };

        if (Path.GetDirectoryName(typeof(object).Assembly.Location) is string runtimeDir)
        {
            var systemRuntime = Path.Combine(runtimeDir, "System.Runtime.dll");
            if (File.Exists(systemRuntime))
            {
                references.Add(MetadataReference.CreateFromFile(systemRuntime));
            }
        }

        return CSharpCompilation.Create(
            assemblyName,
            [syntaxTree],
            references,
            new CSharpCompilationOptions(
                OutputKind.DynamicallyLinkedLibrary,
                nullableContextOptions: NullableContextOptions.Enable));
    }
}
