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

    [Test]
    public async ValueTask LV1002_AcceptsCustomHelperAnnotatedWithAssertionMethod()
    {
        const string source = """
            using LiteVerify.Abstractions.Assertions;
            using LiteVerify.Abstractions.Attributes;

            public sealed class CustomAssertionProof
            {
                [AssertionMethod]
                private static void AssertValid(int value)
                {
                    if (value <= 0)
                    {
                        throw new System.InvalidOperationException("Expected positive value.");
                    }
                }

                [Test]
                public void UsesCustomAssertionMethod()
                {
                    var value = 21 + 21;
                    AssertValid(value);
                }
            }
            """;

        var diagnostics = await RunAnalyzerAsync(source, requireProductionReference: false);
        Expect.That(diagnostics.Any(d => d.Id == "LV1002")).IsFalse();
        Expect.That(diagnostics.Any(d => d.Id == "LV1004")).IsFalse();
    }

    [Test]
    public async ValueTask LV1002_FlagsMethodCallingUnmarkedHelperWithoutExpectation()
    {
        const string source = """
            using LiteVerify.Abstractions.Attributes;

            public sealed class UnmarkedHelperProof
            {
                private static void CheckValue(int value)
                {
                    _ = value;
                }

                [Test]
                public void CallsUnmarkedHelperOnly()
                {
                    var value = 42;
                    CheckValue(value);
                }
            }
            """;

        var diagnostics = await RunAnalyzerAsync(source, requireProductionReference: false);
        Expect.That(diagnostics.Any(d => d.Id == "LV1002" && d.GetMessage().Contains("CallsUnmarkedHelperOnly"))).IsTrue();
    }

    [Test]
    public async ValueTask LV1005_FlagsGenericTaskAndValueTaskReturnTypesAndAllowsValidReturns()
    {
        const string source = """
            using System.Threading.Tasks;
            using LiteVerify.Abstractions.Assertions;
            using LiteVerify.Abstractions.Attributes;

            public sealed class ReturnTypeProof
            {
                [Test]
                public Task<int> InvalidTaskOfIntTest()
                {
                    var result = 1 + 1;
                    Expect.That(result).IsEqualTo(2);
                    return Task.FromResult(result);
                }

                [Test]
                public ValueTask<string> InvalidValueTaskOfStringTest()
                {
                    var result = "ok";
                    Expect.That(result.Length).IsGreaterThan(0);
                    return ValueTask.FromResult(result);
                }

                [Test]
                public void ValidVoidTest()
                {
                    var result = 1 + 1;
                    Expect.That(result).IsEqualTo(2);
                }

                [Test]
                public Task ValidTaskTest()
                {
                    var result = 1 + 1;
                    Expect.That(result).IsEqualTo(2);
                    return Task.CompletedTask;
                }

                [Test]
                public ValueTask ValidValueTaskTest()
                {
                    var result = 1 + 1;
                    Expect.That(result).IsEqualTo(2);
                    return ValueTask.CompletedTask;
                }
            }
            """;

        var diagnostics = await RunAnalyzerAsync(source, requireProductionReference: false);
        var lv1005 = diagnostics.Where(d => d.Id == "LV1005").ToArray();
        Expect.That(lv1005.Length).IsEqualTo(2);
        Expect.That(lv1005.Any(d => d.GetMessage().Contains("InvalidTaskOfIntTest"))).IsTrue();
        Expect.That(lv1005.Any(d => d.GetMessage().Contains("InvalidValueTaskOfStringTest"))).IsTrue();
        Expect.That(lv1005.Any(d => d.GetMessage().Contains("ValidVoidTest"))).IsFalse();
        Expect.That(lv1005.Any(d => d.GetMessage().Contains("ValidTaskTest"))).IsFalse();
        Expect.That(lv1005.Any(d => d.GetMessage().Contains("ValidValueTaskTest"))).IsFalse();
    }

    [Test]
    public async ValueTask LV1006_WarnsOnNonPublicMethodsAndOpenGenericTypesOrMethods()
    {
        const string source = """
            using LiteVerify.Abstractions.Assertions;
            using LiteVerify.Abstractions.Attributes;

            public class VisibilityAndGenericsProof
            {
                [Test]
                internal void InternalMethodTest()
                {
                    var value = 1 + 1;
                    Expect.That(value).IsEqualTo(2);
                }

                [Test]
                private void PrivateMethodTest()
                {
                    var value = 1 + 1;
                    Expect.That(value).IsEqualTo(2);
                }

                [Test]
                protected void ProtectedMethodTest()
                {
                    var value = 1 + 1;
                    Expect.That(value).IsEqualTo(2);
                }

                [Test]
                public void GenericMethodTest<T>()
                {
                    var value = 1 + 1;
                    Expect.That(value).IsEqualTo(2);
                }

                [Test]
                public void ValidPublicTest()
                {
                    var value = 1 + 1;
                    Expect.That(value).IsEqualTo(2);
                }
            }

            public sealed class OpenGenericSuite<T>
            {
                [Test]
                public void TestInsideOpenGenericClass()
                {
                    var value = 1 + 1;
                    Expect.That(value).IsEqualTo(2);
                }
            }
            """;

        var diagnostics = await RunAnalyzerAsync(source, requireProductionReference: false);
        var lv1006 = diagnostics.Where(d => d.Id == "LV1006").ToArray();
        Expect.That(lv1006.Length).IsEqualTo(5);
        Expect.That(lv1006.All(d => d.Severity == DiagnosticSeverity.Warning)).IsTrue();
        Expect.That(lv1006.Any(d => d.GetMessage().Contains("InternalMethodTest"))).IsTrue();
        Expect.That(lv1006.Any(d => d.GetMessage().Contains("PrivateMethodTest"))).IsTrue();
        Expect.That(lv1006.Any(d => d.GetMessage().Contains("ProtectedMethodTest"))).IsTrue();
        Expect.That(lv1006.Any(d => d.GetMessage().Contains("GenericMethodTest"))).IsTrue();
        Expect.That(lv1006.Any(d => d.GetMessage().Contains("TestInsideOpenGenericClass"))).IsTrue();
        Expect.That(lv1006.Any(d => d.GetMessage().Contains("ValidPublicTest"))).IsFalse();
    }

    [Test]
    public async ValueTask LV1007_EnforcesFixtureBindingsOnConcreteTypesAndSkipsAbstractBases()
    {
        const string source = """
            using System.Threading;
            using System.Threading.Tasks;
            using LiteVerify.Abstractions.Assertions;
            using LiteVerify.Abstractions.Attributes;
            using LiteVerify.Abstractions.Fixtures;

            public sealed class StringFixture : ITestFixture<string>
            {
                public ValueTask InitializeAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;

                public ValueTask<FixtureLease<string>> LeaseAsync(IsolationMode isolation, CancellationToken cancellationToken) =>
                    ValueTask.FromResult(new FixtureLease<string>("ready", isolation, static () => ValueTask.CompletedTask));

                public ValueTask DisposeAsync() => ValueTask.CompletedTask;
            }

            public abstract class AbstractContractBase
            {
                [Test]
                public void AbstractBaseTest(FixtureLease<string> lease)
                {
                    Expect.That(lease.State.Length).IsGreaterThan(0);
                }
            }

            public sealed class UnboundFixtureSuite
            {
                [Test]
                public void MissingFixtureTest(FixtureLease<string> lease)
                {
                    Expect.That(lease.State.Length).IsGreaterThan(0);
                }
            }

            [UseFixture<StringFixture>]
            public sealed class ClassBoundFixtureSuite
            {
                [Test]
                public void ClassBoundTest(FixtureLease<string> lease)
                {
                    Expect.That(lease.State.Length).IsGreaterThan(0);
                }
            }

            public sealed class MethodBoundFixtureSuite
            {
                [Test]
                [UseFixture<StringFixture>]
                public void MethodBoundTest(FixtureLease<string> lease)
                {
                    Expect.That(lease.State.Length).IsGreaterThan(0);
                }
            }
            """;

        var diagnostics = await RunAnalyzerAsync(source, requireProductionReference: false);
        var lv1007 = diagnostics.Where(d => d.Id == "LV1007").ToArray();
        Expect.That(lv1007.Length).IsEqualTo(1);
        Expect.That(lv1007[0].GetMessage().Contains("MissingFixtureTest")).IsTrue();
        Expect.That(lv1007.Any(d => d.GetMessage().Contains("AbstractBaseTest"))).IsFalse();
        Expect.That(lv1007.Any(d => d.GetMessage().Contains("ClassBoundTest"))).IsFalse();
        Expect.That(lv1007.Any(d => d.GetMessage().Contains("MethodBoundTest"))).IsFalse();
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
