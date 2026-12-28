using System.Collections.Immutable;
using LiteVerify.Abstractions.Assertions;
using LiteVerify.Abstractions.Attributes;
using LiteVerify.Execution;
using LiteVerify.Simulation;
using LiteVerify.SourceGen.Analyzers;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

namespace LiteVerify.Analyzers.Verify;

public sealed class AnalyzerRulesVerification
{
    [Test]
    public async ValueTask LV1001_FlagsDateTimeUtcNowAndTaskDelayInsideSimulation()
    {
        const string source = """
            using System;
            using System.Threading.Tasks;
            using LiteVerify.Abstractions.Assertions;
            using LiteVerify.Abstractions.Attributes;
            using LiteVerify.Abstractions.Determinism;

            public sealed class BadSimulation
            {
                [Simulation]
                public async ValueTask UsesRealClockAndDelay(SimulationContext sim)
                {
                    var now = DateTime.UtcNow;
                    await Task.Delay(10);
                    Expect.That(now.Year).IsGreaterThan(2000);
                }
            }
            """;

        var diagnostics = await RunAnalyzerAsync(source, requireProductionReference: false);
        var lv1001 = diagnostics.Where(d => d.Id == "LV1001").ToArray();
        Expect.That(lv1001.Length).IsEqualTo(2);
    }

    [Test]
    public async ValueTask LV1002_FlagsVerificationMethodWithoutExpectation()
    {
        const string source = """
            using LiteVerify.Abstractions.Attributes;

            public sealed class EmptyProof
            {
                [Test]
                public void ProvesNothing()
                {
                    var x = 1 + 1;
                    _ = x;
                }
            }
            """;

        var diagnostics = await RunAnalyzerAsync(source, requireProductionReference: false);
        Expect.That(diagnostics.Any(d => d.Id == "LV1002")).IsTrue();
    }

    [Test]
    public async ValueTask LV1003_FlagsProofAssemblyWithZeroProductionReferences()
    {
        const string source = """
            using LiteVerify.Abstractions.Assertions;
            using LiteVerify.Abstractions.Attributes;

            public sealed class IsolatedLambdaProof
            {
                [Test]
                public void TestsLocalLambdaOnly()
                {
                    static int Double(int x) => x * 2;
                    Expect.That(Double(2)).IsEqualTo(4);
                }
            }
            """;

        var diagnostics = await RunAnalyzerAsync(source, requireProductionReference: true);
        Expect.That(diagnostics.Any(d => d.Id == "LV1003")).IsTrue();
    }

    [Test]
    public async ValueTask LV1002_AcceptsStateMachineRunAsyncInsideSimulation()
    {
        const string source = """
            using System.Threading;
            using System.Threading.Tasks;
            using LiteVerify.Abstractions.Assertions;
            using LiteVerify.Abstractions.Attributes;
            using LiteVerify.Abstractions.Determinism;
            using LiteVerify.Simulation;

            public sealed class StateMachineProof
            {
                [Simulation]
                public ValueTask RunsStateMachine(SimulationContext sim, CancellationToken ct)
                {
                    var machine = new StateMachine<int>(
                        static () => 0,
                        [new StateAction<int>("step", static (_, _, _) => ValueTask.CompletedTask)],
                        [new StateInvariant<int>("non-negative", static s => Expect.That(s).IsAtLeast(0))]);
                    return machine.RunAsync(sim, ct);
                }
            }
            """;

        var diagnostics = await RunAnalyzerAsync(source, requireProductionReference: false);
        Expect.That(diagnostics.Any(d => d.Id == "LV1002")).IsFalse();
    }

    [Test]
    public async ValueTask LV1004_FlagsTautologicalExpectationsAndAllowsRealChecks()
    {
        const string source = """
            using LiteVerify.Abstractions.Assertions;
            using LiteVerify.Abstractions.Attributes;

            public sealed class TautologyProof
            {
                [Test]
                public void BadTautologies()
                {
                    var value = 42;
                    Expect.That(true).IsTrue();
                    Expect.That(false).IsFalse();
                    Expect.That(value).IsEqualTo(value);
                }

                private const string ContractVersion = "v1";

                [Test]
                public void RealCheck()
                {
                    var value = 21 + 21;
                    Expect.That(value).IsEqualTo(42);
                    Expect.That(ContractVersion).IsEqualTo("v1");
                }
            }
            """;

        var diagnostics = await RunAnalyzerAsync(source, requireProductionReference: false);
        var lv1004 = diagnostics.Where(d => d.Id == "LV1004").ToArray();
        Expect.That(lv1004.Length).IsEqualTo(3);
        Expect.That(diagnostics.Any(d => d.Id == "LV1002" && d.GetMessage().Contains("BadTautologies"))).IsTrue();
        Expect.That(diagnostics.Any(d => d.Id == "LV1002" && d.GetMessage().Contains("RealCheck"))).IsFalse();
    }

    private static async Task<ImmutableArray<Diagnostic>> RunAnalyzerAsync(
        string source,
        bool requireProductionReference)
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

        var runtimeDir = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
        var systemRuntime = Path.Combine(runtimeDir, "System.Runtime.dll");
        if (File.Exists(systemRuntime))
        {
            references.Add(MetadataReference.CreateFromFile(systemRuntime));
        }

        var compilation = CSharpCompilation.Create(
            "SampleProofAssembly",
            [syntaxTree],
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        var options = new AnalyzerOptions(
            [],
            new DictionaryAnalyzerConfigOptionsProvider(requireProductionReference));

        var withAnalyzers = compilation.WithAnalyzers([new VerificationRulesAnalyzer()], options);
        return await withAnalyzers.GetAnalyzerDiagnosticsAsync();
    }

    private sealed class DictionaryAnalyzerConfigOptionsProvider : AnalyzerConfigOptionsProvider
    {
        private readonly AnalyzerConfigOptions _global;

        public DictionaryAnalyzerConfigOptionsProvider(bool requireProductionReference)
        {
            _global = new SimpleOptions(requireProductionReference);
        }

        public override AnalyzerConfigOptions GlobalOptions => _global;

        public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) => _global;

        public override AnalyzerConfigOptions GetOptions(AdditionalText textFile) => _global;

        private sealed class SimpleOptions : AnalyzerConfigOptions
        {
            private readonly bool _requireProductionReference;

            public SimpleOptions(bool requireProductionReference)
            {
                _requireProductionReference = requireProductionReference;
            }

            public override bool TryGetValue(string key, out string value)
            {
                if (_requireProductionReference &&
                    string.Equals(key, "build_property.LiteVerifyRequireProductionReference", StringComparison.Ordinal))
                {
                    value = "true";
                    return true;
                }

                value = string.Empty;
                return false;
            }
        }
    }
}
