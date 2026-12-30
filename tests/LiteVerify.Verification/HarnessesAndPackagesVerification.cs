using System.Collections.Immutable;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Text;
using LiteVerify.Abstractions.Assertions;
using LiteVerify.Abstractions.Attributes;
using LiteVerify.Abstractions.Fixtures;
using LiteVerify.Diagnostics;
using LiteVerify.Fixtures.Roslyn.Verification;
using LiteVerify.Fixtures.Workspace.Directories;
using LiteVerify.Fixtures.Workspace.Processes;
using LiteVerify.Scoping;
using LiteVerify.Simulation;
using LiteVerify.Snapshots;
using LiteVerify.Streams;
using LiteVerify.Verification.Support;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

namespace LiteVerify.Verification;

/// <summary>
///     End-to-end verification of duplex fault streams, scoped diagnostics captures, environment scoping,
///     workspace/process/git fixtures, Roslyn analyzer/generator verification, and snapshot assertions.
/// </summary>
[Tag("harnesses")]
public sealed class HarnessesAndPackagesVerification
{
    /// <summary>
    ///     Verifies <see cref="FaultInjectingDuplexStream" /> chunk splitting, half-close, virtual latency, and fault injection.
    /// </summary>
    /// <param name="cancellationToken">Cancels stream I/O.</param>
    /// <returns>A task representing completion.</returns>
    [Test]
    public async ValueTask FaultInjectingDuplexStream_ChunkingHalfCloseAndFaults_Work(CancellationToken cancellationToken)
    {
        var clock = new DeterministicClock(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        var (left, right) = FaultInjectingDuplexStream.CreatePair(new StreamFaultOptions
        {
            MaxReadChunkBytes = 3,
            Clock = clock,
            ReadLatency = TimeSpan.FromMilliseconds(10),
            WriteLatency = TimeSpan.FromMilliseconds(5),
        });

        using (left)
        using (right)
        {
            var payload = Encoding.UTF8.GetBytes("LiteVerify!");
            await left.WriteAsync(payload, cancellationToken).ConfigureAwait(false);
            left.CompleteWrites();

            var received = new List<byte>();
            var buffer = new byte[16];
            var reads = 0;
            while (true)
            {
                var read = await right.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
                if (read == 0)
                {
                    break;
                }

                reads++;
                Expect.That(read).IsAtMost(3);
                received.AddRange(buffer[..read]);
            }

            Expect.That(reads).IsGreaterThan(1);
            Expect.That(received.ToArray()).BytesEqual(payload);
            Expect.That(clock.GetTimestamp()).IsGreaterThan(0L);
        }

        var (faultLeft, faultRight) = FaultInjectingDuplexStream.CreatePair(new StreamFaultOptions
        {
            FailAfterBytes = 4,
            FaultExceptionFactory = static () => new IOException("injected-fault"),
        });

        using (faultLeft)
        using (faultRight)
        {
            await faultLeft.WriteAsync(new byte[] { 1, 2, 3, 4 }, cancellationToken).ConfigureAwait(false);
            var fault = await Expect.ThrowsAsync<IOException>(async () =>
            {
                await faultLeft.WriteAsync(new byte[] { 5 }, cancellationToken).ConfigureAwait(false);
            }).ConfigureAwait(false);
            Expect.That(fault.Message).IsEqualTo("injected-fault");
        }
    }

    /// <summary>
    ///     Verifies <see cref="ScopedActivityCapture" /> and <see cref="ScopedMetricCapture" /> isolate parallel tasks.
    /// </summary>
    /// <returns>A task representing completion.</returns>
    [Test]
    public async ValueTask ScopedTelemetryCaptures_UnderParallelTasks_RemainIsolated()
    {
        var sourceName = $"LiteVerify.Verify.Trace.{Guid.NewGuid():N}";
        var meterName = $"LiteVerify.Verify.Meter.{Guid.NewGuid():N}";

        using var source = new ActivitySource(sourceName);
        using var meter = new Meter(meterName);
        var counter = meter.CreateCounter<long>("requests");

        var taskA = Task.Run(() =>
        {
            using var activityCapture = new ScopedActivityCapture(sourceName, "root-a");
            using var metricCapture = new ScopedMetricCapture(meterName, "scope", "A");
            using (var activity = source.StartActivity("op-a"))
            {
                activity?.SetTag("worker", "A");
            }

            counter.Add(1, new KeyValuePair<string, object?>("scope", "A"));
            counter.Add(1, new KeyValuePair<string, object?>("scope", "B"));

            return (
                ActivityNames: activityCapture.Activities.Select(static a => a.OperationName).ToArray(),
                TotalCount: metricCapture.Measurements.Count);
        });

        var taskB = Task.Run(() =>
        {
            using var activityCapture = new ScopedActivityCapture(sourceName, "root-b");
            using var metricCapture = new ScopedMetricCapture(meterName, "scope", "B");
            using (var activity = source.StartActivity("op-b"))
            {
                activity?.SetTag("worker", "B");
            }

            counter.Add(2, new KeyValuePair<string, object?>("scope", "B"));
            return (
                ActivityNames: activityCapture.Activities.Select(static a => a.OperationName).ToArray(),
                TotalCount: metricCapture.Measurements.Count);
        });

        var results = await Task.WhenAll(taskA, taskB).ConfigureAwait(false);
        Expect.That(results[0].ActivityNames).SequenceEqual(["op-a"]);
        Expect.That(results[1].ActivityNames).SequenceEqual(["op-b"]);
        Expect.That(results[0].TotalCount).IsGreaterThan(0);
        Expect.That(results[1].TotalCount).IsGreaterThan(0);
    }

    /// <summary>
    ///     Verifies <see cref="EnvScope.Set" /> and <see cref="EnvScope.SetMany" /> restore original environment values.
    /// </summary>
    [Test]
    [Exclusive("env")]
    public void EnvScope_SetAndSetMany_RestoreOriginalValues()
    {
        const string keyA = "LITEVERIFY_VERIFY_ENV_A";
        const string keyB = "LITEVERIFY_VERIFY_ENV_B";

        var originalA = Environment.GetEnvironmentVariable(keyA);
        var originalB = Environment.GetEnvironmentVariable(keyB);

        using (EnvScope.Set(keyA, "single"))
        {
            Expect.That(Environment.GetEnvironmentVariable(keyA)).IsEqualTo("single");
        }

        Expect.That(Environment.GetEnvironmentVariable(keyA)).IsEqualTo(originalA);

        using (EnvScope.SetMany(new Dictionary<string, string?> { [keyA] = "multi-a", [keyB] = "multi-b" }))
        {
            Expect.That(Environment.GetEnvironmentVariable(keyA)).IsEqualTo("multi-a");
            Expect.That(Environment.GetEnvironmentVariable(keyB)).IsEqualTo("multi-b");
        }

        Expect.That(Environment.GetEnvironmentVariable(keyA)).IsEqualTo(originalA);
        Expect.That(Environment.GetEnvironmentVariable(keyB)).IsEqualTo(originalB);
    }

    /// <summary>
    ///     Verifies <see cref="WorkspaceDirectory" /> file helpers and <see cref="ProcessRunner.RunAsync" /> execution.
    /// </summary>
    /// <param name="cancellationToken">Cancels process execution.</param>
    /// <returns>A task representing completion.</returns>
    [Test]
    public async ValueTask WorkspaceDirectoryAndProcessRunner_CreateAndRunCleanly(CancellationToken cancellationToken)
    {
        string rootPath;
        using (var workspace = WorkspaceDirectory.Create("lv_verify"))
        {
            rootPath = workspace.RootPath;
            workspace.WriteFile("sub/note.txt", "workspace-ok");
            Expect.That(workspace.ReadFile("sub/note.txt")).IsEqualTo("workspace-ok");

            var result = await ProcessRunner.RunAsync(
                "dotnet",
                ["--version"],
                workingDirectory: workspace.RootPath,
                timeout: TimeSpan.FromSeconds(10),
                cancellationToken: cancellationToken).ConfigureAwait(false);

            Expect.That(result.Succeeded).IsTrue();
            Expect.That(result.StandardOutput).IsNotNullOrWhiteSpace();
        }

        Expect.That(Directory.Exists(rootPath)).IsFalse();
    }

    /// <summary>
    ///     Verifies <see cref="GitRepoTemplate{TState}" /> and <see cref="GitWorktreeLease" /> lifecycle.
    /// </summary>
    /// <param name="lease">The leased git repository fixture.</param>
    /// <param name="cancellationToken">Cancels git operations.</param>
    /// <returns>A task representing completion.</returns>
    [Test]
    [UseFixture<SampleGitRepoTemplate>(Isolation = IsolationMode.ClonedDatabase)]
    public async ValueTask GitRepoTemplateAndWorktree_CreateAndCleanUp(
        FixtureLease<SampleGitRepoState> lease,
        CancellationToken cancellationToken)
    {
        Expect.That(lease.State.Context.ReadFile("README.md")).Contains("liteverify-seed");

        string worktreePath;
        await using (var worktree = await lease.State.Context.CreateWorktreeAsync(
            "feature/verify-wt",
            cancellationToken).ConfigureAwait(false))
        {
            worktreePath = worktree.WorktreePath;
            worktree.WriteFile("branch.txt", "worktree-ok");
            Expect.That(worktree.ReadFile("branch.txt")).IsEqualTo("worktree-ok");

            var status = await worktree.RunGitAsync(["status", "--porcelain"], cancellationToken).ConfigureAwait(false);
            Expect.That(status.Succeeded).IsTrue();
            Expect.That(status.StandardOutput).Contains("branch.txt");
        }

        Expect.That(Directory.Exists(worktreePath)).IsFalse();
    }

    /// <summary>
    ///     Verifies <see cref="RoslynVerifier" /> analyzer and incremental generator verification helpers.
    /// </summary>
    /// <param name="cancellationToken">Cancels Roslyn verification.</param>
    /// <returns>A task representing completion.</returns>
    [Test]
    public async ValueTask RoslynVerifier_AnalyzerAndGenerator_Pass(CancellationToken cancellationToken)
    {
        var analyzer = new FlagClassNameAnalyzer();
        await RoslynVerifier.VerifyNoDiagnosticsAsync(
            "public sealed class GoodName { }",
            analyzer,
            cancellationToken: cancellationToken).ConfigureAwait(false);

        await RoslynVerifier.VerifyAnalyzerAsync(
            "public sealed class BadName { }",
            analyzer,
            [new ExpectedDiagnostic { Id = "LVTEST001", Severity = DiagnosticSeverity.Warning, Line = 1 }],
            cancellationToken: cancellationToken).ConfigureAwait(false);

        var summary = RoslynVerifier.VerifyGenerator(
            "public sealed class Host { }",
            new MarkerSourceGenerator());

        Expect.That(summary.GeneratedSources.ContainsKey("Marker.g.cs")).IsTrue();
        Expect.That(summary.GeneratedSources["Marker.g.cs"]).Contains("public static class GeneratedMarker");
    }

    /// <summary>
    ///     Verifies <see cref="ExpectSnapshot.Matches" /> and <see cref="ExpectSnapshot.MatchesJson" />
    ///     update, match, and mismatch diff modes inside an isolated temporary directory.
    /// </summary>
    [Test]
    public void ExpectSnapshot_UpdateMatchAndMismatchDiff_WorkInTempDirectory()
    {
        using var workspace = WorkspaceDirectory.Create("lv_snap");
        var updateOptions = new SnapshotOptions
        {
            SnapshotDirectory = workspace.RootPath,
            UpdateSnapshots = true,
        };
        var verifyOptions = new SnapshotOptions
        {
            SnapshotDirectory = workspace.RootPath,
            UpdateSnapshots = false,
        };

        ExpectSnapshot.Matches("line1\r\nline2\n", name: "text", options: updateOptions);
        ExpectSnapshot.Matches("line1\nline2\n", name: "text", options: verifyOptions);

        var textMismatch = Expect.Throws<AssertionException>(() =>
            ExpectSnapshot.Matches("line1\nline-changed\n", name: "text", options: verifyOptions));
        Expect.That(textMismatch.Message).Contains("Snapshot mismatch");
        Expect.That(textMismatch.Message).Contains("- 2: line2");
        Expect.That(textMismatch.Message).Contains("+ 2: line-changed");

        var jsonUpdateOptions = new SnapshotOptions
        {
            SnapshotDirectory = workspace.RootPath,
            Extension = ".json",
            UpdateSnapshots = true,
        };
        var jsonVerifyOptions = new SnapshotOptions
        {
            SnapshotDirectory = workspace.RootPath,
            Extension = ".json",
            UpdateSnapshots = false,
        };

        ExpectSnapshot.MatchesJson("{\"b\":2,\"a\":1}", name: "doc", options: jsonUpdateOptions);
        ExpectSnapshot.MatchesJson("{ \"a\": 1, \"b\": 2 }", name: "doc", options: jsonVerifyOptions);
    }

#pragma warning disable RS1036, RS1041, RS2008
    /// <summary>
    ///     Minimal diagnostic analyzer used to verify <see cref="RoslynVerifier" />.
    /// </summary>
    [DiagnosticAnalyzer(LanguageNames.CSharp)]
    private sealed class FlagClassNameAnalyzer : DiagnosticAnalyzer
    {
        /// <summary>
        ///     Diagnostic descriptor emitted when a type is named <c>BadName</c>.
        /// </summary>
        private static readonly DiagnosticDescriptor Rule = new(
            id: "LVTEST001",
            title: "Avoid BadName",
            messageFormat: "Type '{0}' is disallowed",
            category: "Test",
            defaultSeverity: DiagnosticSeverity.Warning,
            isEnabledByDefault: true);
#pragma warning restore RS1036, RS1041, RS2008

        /// <inheritdoc />
        public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => [Rule];

        /// <inheritdoc />
        public override void Initialize(AnalysisContext context)
        {
            context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
            context.EnableConcurrentExecution();
            context.RegisterSymbolAction(AnalyzeNamedType, SymbolKind.NamedType);
        }

        /// <summary>
        ///     Reports <see cref="Rule" /> when a named type matches <c>BadName</c>.
        /// </summary>
        /// <param name="context">The symbol analysis context.</param>
        private static void AnalyzeNamedType(SymbolAnalysisContext context)
        {
            if (string.Equals(context.Symbol.Name, "BadName", StringComparison.Ordinal))
            {
                context.ReportDiagnostic(Diagnostic.Create(Rule, context.Symbol.Locations[0], context.Symbol.Name));
            }
        }
    }

    /// <summary>
    ///     Minimal incremental source generator used to verify <see cref="RoslynVerifier.VerifyGenerator(string, IIncrementalGenerator, LiteVerify.Fixtures.Roslyn.Compilation.RoslynVerificationOptions?, bool)" />.
    /// </summary>
    private sealed class MarkerSourceGenerator : IIncrementalGenerator
    {
        /// <inheritdoc />
        public void Initialize(IncrementalGeneratorInitializationContext context)
        {
            context.RegisterPostInitializationOutput(static postInit =>
            {
                postInit.AddSource(
                    "Marker.g.cs",
                    SourceText.From("public static class GeneratedMarker { }\n", Encoding.UTF8));
            });
        }
    }
}
