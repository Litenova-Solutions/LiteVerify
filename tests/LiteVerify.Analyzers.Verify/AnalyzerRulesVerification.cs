using LiteVerify.Abstractions.Assertions;
using LiteVerify.Abstractions.Attributes;
using LiteVerify.Execution;
using LiteVerify.Fixtures.Roslyn.Compilation;
using LiteVerify.Fixtures.Roslyn.Verification;
using LiteVerify.Simulation;
using LiteVerify.SourceGen.Analyzers;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace LiteVerify.Analyzers.Verify;

public sealed class AnalyzerRulesVerification
{
    private static readonly RoslynVerificationOptions DefaultOptions = new()
    {
        AssemblyName = "SampleProofAssembly",
    };

    private static readonly RoslynVerificationOptions RequireProductionRefOptions = new()
    {
        AssemblyName = "SampleProofAssembly",
        GlobalAnalyzerOptions = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["build_property.LiteVerifyRequireProductionReference"] = "true",
        },
    };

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

        await RoslynVerifier.VerifyAnalyzerAsync(
            source,
            new VerificationRulesAnalyzer(),
            [
                new ExpectedDiagnostic { Id = "LV1001", MessageContains = "DateTime.UtcNow" },
                new ExpectedDiagnostic { Id = "LV1001", MessageContains = "Task.Delay" },
            ],
            DefaultOptions);
    }

    [Test]
    public async ValueTask LV1001_FlagsExpandedNonDeterministicCallsAndUsingStatic()
    {
        const string source = """
            using System;
            using System.Diagnostics;
            using System.Security.Cryptography;
            using System.Threading.Tasks;
            using LiteVerify.Abstractions.Assertions;
            using LiteVerify.Abstractions.Attributes;
            using LiteVerify.Abstractions.Determinism;
            using static System.DateTime;

            public sealed class ExpandedBadSimulation
            {
                [Simulation]
                public ValueTask UsesBannedApis(SimulationContext sim)
                {
                    var rng = new Random();
                    var now = UtcNow;
                    var ts = Stopwatch.GetTimestamp();
                    var ticks = Environment.TickCount64;
                    var tp = TimeProvider.System;
                    var crypto = RandomNumberGenerator.GetInt32(10);
                    Expect.That(rng.Next() + now.Year + ts + ticks + tp.GetTimestamp() + crypto).IsGreaterThan(0);
                    return ValueTask.CompletedTask;
                }
            }
            """;

        await RoslynVerifier.VerifyAnalyzerAsync(
            source,
            new VerificationRulesAnalyzer(),
            [
                new ExpectedDiagnostic { Id = "LV1001", MessageContains = "System.Random..ctor" },
                new ExpectedDiagnostic { Id = "LV1001", MessageContains = "UtcNow" },
                new ExpectedDiagnostic { Id = "LV1001", MessageContains = "Stopwatch.GetTimestamp" },
                new ExpectedDiagnostic { Id = "LV1001", MessageContains = "Environment.TickCount64" },
                new ExpectedDiagnostic { Id = "LV1001", MessageContains = "TimeProvider.System" },
                new ExpectedDiagnostic { Id = "LV1001", MessageContains = "RandomNumberGenerator.GetInt32" },
            ],
            DefaultOptions);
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

        await RoslynVerifier.VerifyAnalyzerAsync(
            source,
            new VerificationRulesAnalyzer(),
            [
                new ExpectedDiagnostic { Id = "LV1002", MessageContains = "ProvesNothing" },
            ],
            DefaultOptions);
    }

    [Test]
    public async ValueTask LV1002_FlagsExpectationBuriedInsideUninvokedLambda()
    {
        const string source = """
            using System;
            using LiteVerify.Abstractions.Assertions;
            using LiteVerify.Abstractions.Attributes;

            public sealed class UninvokedLambdaProof
            {
                [Test]
                public void OnlyAssertsInsideUninvokedLambda()
                {
                    var x = true;
                    Action a = () => Expect.That(x).IsTrue();
                    _ = a;
                }
            }
            """;

        await RoslynVerifier.VerifyAnalyzerAsync(
            source,
            new VerificationRulesAnalyzer(),
            [
                new ExpectedDiagnostic { Id = "LV1002", MessageContains = "OnlyAssertsInsideUninvokedLambda" },
            ],
            DefaultOptions);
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

        var compilation = CreateMinimalCompilation("SampleProofAssembly", source);
        var diagnostics = await RoslynVerifier.GetAnalyzerDiagnosticsAsync(
            compilation,
            [new VerificationRulesAnalyzer()],
            RequireProductionRefOptions);

        Expect.That(diagnostics.Any(d => d.Id == "LV1003")).IsTrue();
    }

    [Test]
    public async ValueTask LV1003_FlagsNonFrameworkAssemblyNamedSystemsBillingReferencingLiteVerify()
    {
        const string source = """
            using LiteVerify.Abstractions.Assertions;
            using LiteVerify.Abstractions.Attributes;

            namespace Systems.Billing;

            public sealed class BillingProof
            {
                [Test]
                public void CalculatesTotal()
                {
                    var total = 20 + 22;
                    Expect.That(total).IsEqualTo(42);
                }
            }
            """;

        var compilation = CreateMinimalCompilation("Systems.Billing", source);
        var diagnostics = await RoslynVerifier.GetAnalyzerDiagnosticsAsync(
            compilation,
            [new VerificationRulesAnalyzer()],
            RequireProductionRefOptions);

        Expect.That(diagnostics.Any(d => d.Id == "LV1003" && d.GetMessage().Contains("Systems.Billing"))).IsTrue();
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

        await RoslynVerifier.VerifyNoDiagnosticsAsync(source, new VerificationRulesAnalyzer(), DefaultOptions);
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

        await RoslynVerifier.VerifyAnalyzerAsync(
            source,
            new VerificationRulesAnalyzer(),
            [
                new ExpectedDiagnostic { Id = "LV1004" },
                new ExpectedDiagnostic { Id = "LV1004" },
                new ExpectedDiagnostic { Id = "LV1004" },
                new ExpectedDiagnostic { Id = "LV1002", MessageContains = "BadTautologies" },
            ],
            DefaultOptions);
    }

    [Test]
    public async ValueTask LV1004_DoesNotFalsePositiveOnSideEffectIndexOrDistinctWhitespaceStrings()
    {
        const string source = """
            using System.Collections.Generic;
            using LiteVerify.Abstractions.Assertions;
            using LiteVerify.Abstractions.Attributes;

            public sealed class NonTautologyProof
            {
                [Test]
                public void SideEffectAndDistinctStrings()
                {
                    var arr = new[] { 1, 2 };
                    var i = 0;
                    Expect.That(arr[i++]).IsEqualTo(arr[i++]);

                    var dict = new Dictionary<string, int>
                    {
                        ["a b"] = 1,
                        ["ab"] = 1,
                    };
                    Expect.That(dict["a b"]).IsEqualTo(dict["ab"]);
                }
            }
            """;

        await RoslynVerifier.VerifyNoDiagnosticsAsync(source, new VerificationRulesAnalyzer(), DefaultOptions);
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

        await RoslynVerifier.VerifyNoDiagnosticsAsync(source, new VerificationRulesAnalyzer(), DefaultOptions);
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

        await RoslynVerifier.VerifyAnalyzerAsync(
            source,
            new VerificationRulesAnalyzer(),
            [
                new ExpectedDiagnostic { Id = "LV1002", MessageContains = "CallsUnmarkedHelperOnly" },
            ],
            DefaultOptions);
    }

    [Test]
    public async ValueTask LV1005_FlagsInvalidReturnTypesIncludingIntAndAsyncVoidAndAllowsValidReturns()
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
                public int InvalidIntReturnTest()
                {
                    var result = 1 + 1;
                    Expect.That(result).IsEqualTo(2);
                    return result;
                }

                [Test]
                public async void InvalidAsyncVoidTest()
                {
                    await Task.Yield();
                    var result = 1 + 1;
                    Expect.That(result).IsEqualTo(2);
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

        await RoslynVerifier.VerifyAnalyzerAsync(
            source,
            new VerificationRulesAnalyzer(),
            [
                new ExpectedDiagnostic { Id = "LV1005", MessageContains = "InvalidTaskOfIntTest" },
                new ExpectedDiagnostic { Id = "LV1005", MessageContains = "InvalidValueTaskOfStringTest" },
                new ExpectedDiagnostic { Id = "LV1005", MessageContains = "InvalidIntReturnTest" },
                new ExpectedDiagnostic { Id = "LV1005", MessageContains = "InvalidAsyncVoidTest" },
            ],
            DefaultOptions);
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

        await RoslynVerifier.VerifyAnalyzerAsync(
            source,
            new VerificationRulesAnalyzer(),
            [
                new ExpectedDiagnostic { Id = "LV1006", Severity = DiagnosticSeverity.Warning, MessageContains = "InternalMethodTest" },
                new ExpectedDiagnostic { Id = "LV1006", Severity = DiagnosticSeverity.Warning, MessageContains = "PrivateMethodTest" },
                new ExpectedDiagnostic { Id = "LV1006", Severity = DiagnosticSeverity.Warning, MessageContains = "ProtectedMethodTest" },
                new ExpectedDiagnostic { Id = "LV1006", Severity = DiagnosticSeverity.Warning, MessageContains = "GenericMethodTest" },
                new ExpectedDiagnostic { Id = "LV1006", Severity = DiagnosticSeverity.Warning, MessageContains = "TestInsideOpenGenericClass" },
            ],
            DefaultOptions);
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

        await RoslynVerifier.VerifyAnalyzerAsync(
            source,
            new VerificationRulesAnalyzer(),
            [
                new ExpectedDiagnostic { Id = "LV1007", MessageContains = "MissingFixtureTest" },
            ],
            DefaultOptions);
    }

    [Test]
    public async ValueTask Analyzer_IgnoresUnrelatedTestAndCaseAttributesFromOtherNamespaces()
    {
        const string source = """
            using System;

            namespace OtherFramework;

            [AttributeUsage(AttributeTargets.Method)]
            public sealed class TestAttribute : Attribute;

            [AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
            public sealed class CaseAttribute(params object?[] args) : Attribute;

            public sealed class ForeignTests
            {
                [Test]
                [Case(1)]
                public int NotALiteVerifyTest(int x)
                {
                    return x;
                }
            }
            """;

        await RoslynVerifier.VerifyNoDiagnosticsAsync(source, new VerificationRulesAnalyzer(), DefaultOptions);
    }

    private static CSharpCompilation CreateMinimalCompilation(string assemblyName, string source)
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
