using System.Text.Json;
using LiteVerify.Abstractions.Assertions;
using LiteVerify.Abstractions.Attributes;
using LiteVerify.Abstractions.Discovery;
using LiteVerify.Abstractions.Execution;
using LiteVerify.Abstractions.Outcomes;
using LiteVerify.Execution;
using LiteVerify.TestingPlatform;

namespace LiteVerify.Verification;

/// <summary>
///     Verification suite covering <see cref="LiteVerifyApplication" /> CLI validation,
///     <c>LITEVERIFY_UPDATE_SNAPSHOTS</c> environment restoration, single-copy log capture,
///     and atomic <see cref="VerificationReportWriter" /> output.
/// </summary>
[Tag("reporting")]
public sealed class TestingPlatformAndReportingVerification
{
    /// <summary>
    ///     Verifies invalid LiteVerify CLI flags fail fast with <see cref="ArgumentException" />.
    /// </summary>
    /// <param name="cancellationToken">Cancels execution.</param>
    /// <returns>Completes when assertions finish.</returns>
    [Test]
    public async ValueTask InvalidCliFlags_ThrowArgumentException(CancellationToken cancellationToken)
    {
        string[][] invalidArgSets =
        [
            ["--seed", "not-a-seed"],
            ["--max-concurrency", "0"],
            ["--slowest", "-1"],
            ["--kind", "Bogus"],
            ["--report-json", ""],
        ];

        foreach (var args in invalidArgSets)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await Expect.ThrowsAsync<ArgumentException>(async () =>
            {
                await LiteVerifyApplication.RunAsync(args, static _ => { }).ConfigureAwait(false);
            }, $"Expected ArgumentException for args: {string.Join(' ', args)}").ConfigureAwait(false);
        }
    }

    /// <summary>
    ///     Verifies <c>ctx.Log(...)</c> lines appear once in <see cref="TestReport.Logs" />
    ///     and are not duplicated into <see cref="TestReport.StandardOutput" />.
    /// </summary>
    /// <param name="cancellationToken">Cancels execution.</param>
    /// <returns>Completes when assertions finish.</returns>
    [Test]
    public async ValueTask TestLogs_AreNotDuplicatedInReport(CancellationToken cancellationToken)
    {
        var marker = $"unique-log-{Guid.NewGuid():N}";
        var descriptor = CreateDescriptor("Logs.SingleCopy", ctx =>
        {
            ctx.Log(marker);
            return ValueTask.CompletedTask;
        });

        var builder = new LiteVerifyBuilder().AddManifest(new InlineManifest([descriptor]));
        await using var runner = builder.Build();
        var reports = await runner.RunAsync([descriptor], cancellationToken: cancellationToken).ConfigureAwait(false);

        Expect.That(reports).HasCount(1);
        Expect.That(reports[0].Logs).HasCount(1);
        Expect.That(reports[0].Logs[0]).IsEqualTo(marker);
        Expect.That(reports[0].StandardOutput ?? string.Empty).DoesNotContain(marker);
    }

    /// <summary>
    ///     Verifies <c>LITEVERIFY_UPDATE_SNAPSHOTS</c> is restored to its prior value after
    ///     <see cref="LiteVerifyApplication.RunAsync(string[], Action{LiteVerifyBuilder})" /> returns.
    /// </summary>
    /// <param name="cancellationToken">Cancels execution.</param>
    /// <returns>Completes when assertions finish.</returns>
    [Test]
    [Exclusive("env")]
    public async ValueTask RunAsync_RestoresUpdateSnapshotsEnvironmentVariable(CancellationToken cancellationToken)
    {
        var previous = Environment.GetEnvironmentVariable("LITEVERIFY_UPDATE_SNAPSHOTS");
        try
        {
            Environment.SetEnvironmentVariable("LITEVERIFY_UPDATE_SNAPSHOTS", "sentinel-value");
            var exitCode = await LiteVerifyApplication.RunAsync(
                ["--update-snapshots", "--help"],
                static _ => { }).ConfigureAwait(false);

            Expect.That(exitCode).IsEqualTo(0);
            Expect.That(Environment.GetEnvironmentVariable("LITEVERIFY_UPDATE_SNAPSHOTS")).IsEqualTo("sentinel-value");
            cancellationToken.ThrowIfCancellationRequested();
        }
        finally
        {
            Environment.SetEnvironmentVariable("LITEVERIFY_UPDATE_SNAPSHOTS", previous);
        }
    }

    /// <summary>
    ///     Verifies <see cref="VerificationReportWriter.Write" /> writes valid, deterministically ordered JSON
    ///     atomically with no leftover temporary sibling files.
    /// </summary>
    [Test]
    public void VerificationReportWriter_WritesValidDeterministicJsonAtomically()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"lv_report_{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            var outputPath = Path.Combine(directory, "report.json");
            var second = CreateReport("B.Second", new TestOutcome.Failed { Message = "boom" }, TimeSpan.FromMilliseconds(20));
            var first = CreateReport("A.First", new TestOutcome.Passed(), TimeSpan.FromMilliseconds(10));

            VerificationReportWriter.Write(outputPath, [second, first]);

            Expect.That(File.Exists(outputPath)).IsTrue();
            Expect.That(Directory.GetFiles(directory, "*.tmp")).IsEmpty();

            using var document = JsonDocument.Parse(File.ReadAllText(outputPath));
            var root = document.RootElement;
            Expect.That(root.GetProperty("schemaVersion").GetInt32()).IsEqualTo(VerificationReportWriter.SchemaVersion);

            var summary = root.GetProperty("summary");
            Expect.That(summary.GetProperty("total").GetInt32()).IsEqualTo(2);
            Expect.That(summary.GetProperty("passed").GetInt32()).IsEqualTo(1);
            Expect.That(summary.GetProperty("failed").GetInt32()).IsEqualTo(1);

            var results = root.GetProperty("results");
            Expect.That(results.GetArrayLength()).IsEqualTo(2);
            Expect.That(results[0].GetProperty("displayName").GetString()).IsEqualTo("A.First");
            Expect.That(results[1].GetProperty("displayName").GetString()).IsEqualTo("B.Second");
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    private static TestReport CreateReport(string name, TestOutcome outcome, TimeSpan duration)
    {
        return new TestReport
        {
            Descriptor = CreateDescriptor(name, static _ => ValueTask.CompletedTask),
            Outcome = outcome,
            StartedAtUtc = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero),
            Duration = duration,
        };
    }

    private static TestDescriptor CreateDescriptor(string name, Func<TestExecutionContext, ValueTask> invokeAsync)
    {
        return new TestDescriptor
        {
            Id = new TestId($"LiteVerify.Verification.{name}"),
            DisplayName = name,
            Kind = TestKind.Test,
            AssemblyFullName = typeof(TestingPlatformAndReportingVerification).Assembly.FullName ?? string.Empty,
            AssemblyName = typeof(TestingPlatformAndReportingVerification).Assembly.GetName().Name ?? string.Empty,
            Namespace = "LiteVerify.Verification",
            TypeName = nameof(TestingPlatformAndReportingVerification),
            MethodName = name.Replace('.', '_'),
            ParameterTypeFullNames = [],
            ReturnTypeFullName = typeof(ValueTask).FullName ?? "System.Threading.Tasks.ValueTask",
            Location = new SourceLocation("TestingPlatformAndReportingVerification.cs", 1, 1),
            InvokeAsync = invokeAsync,
        };
    }

    private sealed class InlineManifest : IVerificationManifest
    {
        public InlineManifest(IReadOnlyList<TestDescriptor> tests)
        {
            Tests = tests;
        }

        public IReadOnlyList<TestDescriptor> Tests { get; }
    }
}
