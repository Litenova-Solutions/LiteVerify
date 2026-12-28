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

        var properties = new List<IProperty>(7)
        {
            stateProperty,
            CreateMethodIdentifier(report.Descriptor),
            CreateFileLocation(report.Descriptor),
            new TrxFullyQualifiedTypeNameProperty(fqn),
            new TimingProperty(new TimingInfo(report.StartedAtUtc, report.StartedAtUtc + report.Duration, report.Duration)),
        };

        if (!string.IsNullOrWhiteSpace(report.StandardOutput))
        {
            properties.Add(new StandardOutputProperty(report.StandardOutput));
        }

        return new TestNode
        {
            Uid = new TestNodeUid(report.Descriptor.Id.Value),
            DisplayName = report.Descriptor.DisplayName,
            Properties = new PropertyBag([.. properties]),
        };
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
        return new TestMethodIdentifierProperty(
            assemblyFullName: descriptor.AssemblyFullName,
            @namespace: descriptor.Namespace,
            typeName: descriptor.TypeName,
            methodName: descriptor.MethodName,
            methodArity: descriptor.MethodArity,
            parameterTypeFullNames: [.. descriptor.ParameterTypeFullNames],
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
