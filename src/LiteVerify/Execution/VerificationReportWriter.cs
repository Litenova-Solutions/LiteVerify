using System.Text.Json;
using LiteVerify.Abstractions.Outcomes;

namespace LiteVerify.Execution;

/// <summary>
///     Zero-reflection, NativeAOT-compatible JSON report writer emitting structured verification metadata
///     and outcomes from completed <see cref="TestReport" /> entries.
/// </summary>
/// <remarks>
///     Reports are written to a temporary sibling file and atomically moved into place so concurrent readers never
///     observe a partially written JSON document. Entries are sorted deterministically by <see cref="Abstractions.Discovery.TestId" />.
/// </remarks>
public static class VerificationReportWriter
{
    /// <summary>
    ///     Current schema version emitted by <see cref="Write" />.
    /// </summary>
    public const int SchemaVersion = 1;

    /// <summary>
    ///     Writes <paramref name="reports" /> atomically as a formatted JSON document at <paramref name="outputPath" />.
    /// </summary>
    /// <param name="outputPath">Destination file path for the JSON report.</param>
    /// <param name="reports">Completed test reports from a verification run.</param>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="outputPath" /> is <see langword="null" />, empty, or whitespace.
    /// </exception>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="reports" /> is <see langword="null" />.
    /// </exception>
    public static void Write(string outputPath, IReadOnlyList<TestReport> reports)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(outputPath);
        ArgumentNullException.ThrowIfNull(reports);

        var fullPath = Path.GetFullPath(outputPath);
        var directory = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var ordered = reports
            .OrderBy(r => r.Descriptor.Id.Value, StringComparer.Ordinal)
            .ToArray();

        var passed = 0;
        var failed = 0;
        var skipped = 0;
        var falsified = 0;
        var refuted = 0;
        var totalDurationMs = 0d;

        foreach (var report in ordered)
        {
            totalDurationMs += report.Duration.TotalMilliseconds;
            switch (report.Outcome)
            {
                case TestOutcome.Passed:
                    passed++;
                    break;
                case TestOutcome.Failed:
                    failed++;
                    break;
                case TestOutcome.Skipped:
                    skipped++;
                    break;
                case TestOutcome.Falsified:
                    falsified++;
                    break;
                case TestOutcome.Refuted:
                    refuted++;
                    break;
            }
        }

        var tempPath = $"{fullPath}.{Guid.NewGuid():N}.tmp";
        try
        {
            using (var stream = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None))
            using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
            {
                writer.WriteStartObject();
                writer.WriteNumber("schemaVersion", SchemaVersion);
                writer.WriteString("assembly", ordered.Length > 0 ? ordered[0].Descriptor.AssemblyFullName : string.Empty);
                writer.WriteString("generatedAtUtc", DateTimeOffset.UtcNow.ToString("O"));

                writer.WriteStartObject("summary");
                writer.WriteNumber("total", ordered.Length);
                writer.WriteNumber("passed", passed);
                writer.WriteNumber("failed", failed);
                writer.WriteNumber("skipped", skipped);
                writer.WriteNumber("falsified", falsified);
                writer.WriteNumber("refuted", refuted);
                writer.WriteNumber("durationMs", Math.Round(totalDurationMs, 3));
                writer.WriteEndObject();

                writer.WriteStartArray("results");
                foreach (var report in ordered)
                {
                    WriteReportEntry(writer, report);
                }

                writer.WriteEndArray();
                writer.WriteEndObject();
            }

            File.Move(tempPath, fullPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }
        }
    }

    /// <summary>
    ///     Writes one <see cref="TestReport" /> object to <paramref name="writer" />.
    /// </summary>
    /// <param name="writer">The active JSON writer.</param>
    /// <param name="report">The completed verification report.</param>
    private static void WriteReportEntry(Utf8JsonWriter writer, TestReport report)
    {
        var descriptor = report.Descriptor;

        writer.WriteStartObject();
        writer.WriteString("id", descriptor.Id.Value);
        writer.WriteString("displayName", descriptor.DisplayName);
        writer.WriteString("kind", descriptor.Kind.ToString());

        writer.WriteStartArray("tags");
        foreach (var tag in descriptor.Tags)
        {
            writer.WriteStringValue(tag);
        }

        writer.WriteEndArray();

        writer.WriteString("assembly", descriptor.AssemblyFullName);
        writer.WriteString("namespace", descriptor.Namespace);
        writer.WriteString("typeName", descriptor.TypeName);
        writer.WriteString("methodName", descriptor.MethodName);
        writer.WriteString("isolationMode", descriptor.IsolationMode.ToString());

        if (descriptor.FixtureType is not null)
        {
            writer.WriteString("fixtureType", descriptor.FixtureType.Name);
        }
        else
        {
            writer.WriteNull("fixtureType");
        }

        writer.WriteNumber("runs", descriptor.Runs);
        writer.WriteNumber("maxSteps", descriptor.MaxSteps);

        if (report.RootSeed is { } seed)
        {
            writer.WriteString("rootSeed", seed.ToString());
        }
        else
        {
            writer.WriteNull("rootSeed");
        }

        writer.WriteString("startedAtUtc", report.StartedAtUtc.ToString("O"));
        writer.WriteNumber("durationMs", Math.Round(report.Duration.TotalMilliseconds, 3));

        WriteOutcomeFields(writer, report.Outcome);

        writer.WriteStartObject("location");
        writer.WriteString("file", descriptor.Location.FilePath);
        writer.WriteNumber("line", descriptor.Location.Line);
        writer.WriteNumber("column", descriptor.Location.Column);
        writer.WriteEndObject();

        writer.WriteEndObject();
    }

    /// <summary>
    ///     Writes the normalized outcome discriminator and outcome-specific diagnostic fields.
    /// </summary>
    /// <param name="writer">The active JSON writer.</param>
    /// <param name="outcome">The terminal outcome.</param>
    private static void WriteOutcomeFields(Utf8JsonWriter writer, TestOutcome outcome)
    {
        switch (outcome)
        {
            case TestOutcome.Passed passed:
                writer.WriteString("outcome", "Passed");
                if (passed.Summary is not null)
                {
                    writer.WriteString("summary", passed.Summary);
                }
                else
                {
                    writer.WriteNull("summary");
                }

                writer.WriteNull("message");
                break;

            case TestOutcome.Skipped skipped:
                writer.WriteString("outcome", "Skipped");
                writer.WriteNull("summary");
                writer.WriteString("message", skipped.Reason);
                break;

            case TestOutcome.Failed failed:
                writer.WriteString("outcome", "Failed");
                writer.WriteNull("summary");
                writer.WriteString("message", failed.Message);
                break;

            case TestOutcome.Falsified falsified:
                writer.WriteString("outcome", "Falsified");
                writer.WriteNull("summary");
                writer.WriteString("message", falsified.Message);
                writer.WriteNumber("shrinkSteps", falsified.ShrinkSteps);
                writer.WriteStartArray("traceLines");
                foreach (var line in falsified.TraceLines)
                {
                    writer.WriteStringValue(line);
                }

                writer.WriteEndArray();
                break;

            case TestOutcome.Refuted refuted:
                writer.WriteString("outcome", "Refuted");
                writer.WriteNull("summary");
                writer.WriteString("message", refuted.Message);
                writer.WriteStartObject("counterexample");
                foreach (var pair in refuted.Counterexample.OrderBy(p => p.Key, StringComparer.Ordinal))
                {
                    writer.WriteString(pair.Key, pair.Value);
                }

                writer.WriteEndObject();
                break;
        }
    }
}
