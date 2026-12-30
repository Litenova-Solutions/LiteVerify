using LiteVerify.Abstractions.Discovery;
using LiteVerify.Abstractions.Outcomes;
using Microsoft.Testing.Extensions.TrxReport.Abstractions;
using Microsoft.Testing.Platform.Extensions.Messages;

namespace LiteVerify.TestingPlatform;

/// <summary>
///     Maps <see cref="TestDescriptor" /> and <see cref="TestReport" /> values into MTP <see cref="TestNode" /> messages
///     with exact ECMA-335 identifiers and editor file/line spans.
/// </summary>
internal static class MtpNodeMapper
{
    /// <summary>
    ///     Builds a discovered <see cref="TestNode" /> for IDE Test Explorer registration.
    /// </summary>
    /// <param name="descriptor">The compiled test descriptor.</param>
    /// <returns>The MTP test node.</returns>
    public static TestNode CreateDiscoveredNode(TestDescriptor descriptor)
    {
        return CreateBaseNode(descriptor, DiscoveredTestNodeStateProperty.CachedInstance);
    }

    /// <summary>
    ///     Builds an in-progress <see cref="TestNode" /> emitted right before execution starts.
    /// </summary>
    /// <param name="descriptor">The compiled test descriptor.</param>
    /// <returns>The MTP test node.</returns>
    public static TestNode CreateInProgressNode(TestDescriptor descriptor)
    {
        return CreateBaseNode(descriptor, InProgressTestNodeStateProperty.CachedInstance);
    }

    /// <summary>
    ///     Builds a terminal <see cref="TestNode" /> carrying pass/fail/skip/falsified/refuted state and timing.
    /// </summary>
    /// <param name="report">The completed test report.</param>
    /// <returns>The MTP test node.</returns>
    public static TestNode CreateCompletedNode(TestReport report)
    {
        IProperty stateProperty = report.Outcome switch
        {
            TestOutcome.Passed => PassedTestNodeStateProperty.CachedInstance,
            TestOutcome.Skipped skipped => new SkippedTestNodeStateProperty(skipped.Reason),
            TestOutcome.Failed failed => failed.Exception is not null
                ? new FailedTestNodeStateProperty(failed.Exception, failed.Message)
                : new FailedTestNodeStateProperty(failed.Message),
            TestOutcome.Falsified falsified => falsified.Exception is not null
                ? new FailedTestNodeStateProperty(falsified.Exception, $"[seed={falsified.Seed}] {falsified.Message}")
                : new FailedTestNodeStateProperty($"[seed={falsified.Seed}] {falsified.Message}"),
            TestOutcome.Refuted refuted => new FailedTestNodeStateProperty(refuted.Message),
            _ => new FailedTestNodeStateProperty("Unknown verification outcome."),
        };

        var fqn = string.IsNullOrEmpty(report.Descriptor.Namespace)
            ? report.Descriptor.TypeName
            : $"{report.Descriptor.Namespace}.{report.Descriptor.TypeName}";

        var combinedOutput = BuildStandardOutput(report);

        PropertyBag properties;
        if (report.Artifacts.Count == 0)
        {
            properties = !string.IsNullOrWhiteSpace(combinedOutput)
                ? new PropertyBag(
                    stateProperty,
                    CreateMethodIdentifier(report.Descriptor),
                    CreateFileLocation(report.Descriptor),
                    new TrxFullyQualifiedTypeNameProperty(fqn),
                    new TimingProperty(new TimingInfo(report.StartedAtUtc, report.StartedAtUtc + report.Duration, report.Duration)),
                    new StandardOutputProperty(combinedOutput))
                : new PropertyBag(
                    stateProperty,
                    CreateMethodIdentifier(report.Descriptor),
                    CreateFileLocation(report.Descriptor),
                    new TrxFullyQualifiedTypeNameProperty(fqn),
                    new TimingProperty(new TimingInfo(report.StartedAtUtc, report.StartedAtUtc + report.Duration, report.Duration)));
        }
        else
        {
            var propertyList = new List<IProperty>(6 + report.Artifacts.Count)
            {
                stateProperty,
                CreateMethodIdentifier(report.Descriptor),
                CreateFileLocation(report.Descriptor),
                new TrxFullyQualifiedTypeNameProperty(fqn),
                new TimingProperty(new TimingInfo(report.StartedAtUtc, report.StartedAtUtc + report.Duration, report.Duration)),
            };

            if (!string.IsNullOrWhiteSpace(combinedOutput))
            {
                propertyList.Add(new StandardOutputProperty(combinedOutput));
            }

            foreach (var artifact in report.Artifacts)
            {
                var fileInfo = ResolveArtifactFile(artifact);
                if (fileInfo is not null)
                {
                    propertyList.Add(new FileArtifactProperty(fileInfo, artifact.Name, artifact.Description ?? string.Empty));
                }
            }

            properties = new PropertyBag([.. propertyList]);
        }

        return new TestNode
        {
            Uid = new TestNodeUid(report.Descriptor.Id.Value),
            DisplayName = report.Descriptor.DisplayName,
            Properties = properties,
        };
    }

    /// <summary>
    ///     Combines captured <see cref="TestReport.StandardOutput" /> and <see cref="TestReport.Logs" /> into one output string.
    /// </summary>
    /// <param name="report">The completed test report.</param>
    /// <returns>The combined diagnostic text, or <see langword="null" /> when neither output nor logs were emitted.</returns>
    private static string? BuildStandardOutput(TestReport report)
    {
        var hasStdOut = !string.IsNullOrWhiteSpace(report.StandardOutput);
        var hasLogs = report.Logs.Count > 0;

        if (!hasStdOut && !hasLogs)
        {
            return null;
        }

        if (hasStdOut && !hasLogs)
        {
            return report.StandardOutput;
        }

        var joinedLogs = string.Join(Environment.NewLine, report.Logs);
        return hasStdOut
            ? $"{report.StandardOutput}{Environment.NewLine}{joinedLogs}"
            : joinedLogs;
    }

    /// <summary>
    ///     Resolves a <see cref="LiteVerify.Abstractions.Execution.TestArtifact" /> to a <see cref="FileInfo" />,
    ///     materializing inline text content into the LiteVerify temporary artifacts directory when needed.
    /// </summary>
    /// <param name="artifact">The diagnostic artifact to attach.</param>
    /// <returns>The resolved file reference, or <see langword="null" /> when neither file nor text content is available.</returns>
    private static FileInfo? ResolveArtifactFile(LiteVerify.Abstractions.Execution.TestArtifact artifact)
    {
        if (!string.IsNullOrWhiteSpace(artifact.FilePath) && File.Exists(artifact.FilePath))
        {
            return new FileInfo(artifact.FilePath);
        }

        if (artifact.TextContent is null)
        {
            return null;
        }

        var artifactDirectory = Path.Combine(Path.GetTempPath(), "liteverify-artifacts");
        Directory.CreateDirectory(artifactDirectory);

        var safeName = SanitizeFileName(artifact.Name);
        var uniquePrefix = Guid.NewGuid().ToString("N")[..8];
        var targetPath = Path.Combine(artifactDirectory, $"{uniquePrefix}-{safeName}");
        File.WriteAllText(targetPath, artifact.TextContent);
        return new FileInfo(targetPath);
    }

    /// <summary>
    ///     Replaces invalid file-name characters with underscores and falls back to <c>artifact.txt</c> when empty.
    /// </summary>
    /// <param name="name">Logical artifact name.</param>
    /// <returns>A sanitized single-segment file name.</returns>
    private static string SanitizeFileName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return "artifact.txt";
        }

        var invalidChars = Path.GetInvalidFileNameChars();
        var buffer = name.ToCharArray();
        for (var i = 0; i < buffer.Length; i++)
        {
            if (Array.IndexOf(invalidChars, buffer[i]) >= 0)
            {
                buffer[i] = '_';
            }
        }

        return new string(buffer);
    }

    /// <summary>
    ///     Creates a base <see cref="TestNode" /> carrying method identity, file location, and state.
    /// </summary>
    /// <param name="descriptor">The descriptor.</param>
    /// <param name="stateProperty">The state property.</param>
    /// <returns>The populated test node.</returns>
    private static TestNode CreateBaseNode(TestDescriptor descriptor, IProperty stateProperty)
    {
        return new TestNode
        {
            Uid = new TestNodeUid(descriptor.Id.Value),
            DisplayName = descriptor.DisplayName,
            Properties = new PropertyBag(
                stateProperty,
                CreateMethodIdentifier(descriptor),
                CreateFileLocation(descriptor)),
        };
    }

    /// <summary>
    ///     Creates the ECMA-335 <see cref="TestMethodIdentifierProperty" /> required by Rider, Visual Studio, and TRX.
    /// </summary>
    /// <param name="descriptor">The descriptor.</param>
    /// <returns>The method identifier property.</returns>
    private static TestMethodIdentifierProperty CreateMethodIdentifier(TestDescriptor descriptor)
    {
        var parameterTypeFullNames = descriptor.ParameterTypeFullNames as string[]
            ?? [.. descriptor.ParameterTypeFullNames];

        return new TestMethodIdentifierProperty(
            assemblyFullName: descriptor.AssemblyFullName,
            @namespace: descriptor.Namespace,
            typeName: descriptor.TypeName,
            methodName: descriptor.MethodName,
            methodArity: descriptor.MethodArity,
            parameterTypeFullNames: parameterTypeFullNames,
            returnTypeFullName: descriptor.ReturnTypeFullName);
    }

    /// <summary>
    ///     Creates the <see cref="TestFileLocationProperty" /> placing editor gutter icons on the exact declaration line.
    /// </summary>
    /// <param name="descriptor">The descriptor.</param>
    /// <returns>The file location property.</returns>
    private static TestFileLocationProperty CreateFileLocation(TestDescriptor descriptor)
    {
        var position = new LinePosition(descriptor.Location.Line, descriptor.Location.Column);
        return new TestFileLocationProperty(descriptor.Location.FilePath, new LinePositionSpan(position, position));
    }
}
