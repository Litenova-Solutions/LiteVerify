using System.Reflection;
using LiteVerify.Abstractions.Discovery;
using LiteVerify.Execution;
using Microsoft.Testing.Platform.Extensions.Messages;
using Microsoft.Testing.Platform.Extensions.TestFramework;
using Microsoft.Testing.Platform.Requests;

namespace LiteVerify.TestingPlatform;

/// <summary>
///     Native <see cref="ITestFramework" /> implementation bridging <see cref="VerificationRunner" /> into
///     Microsoft.Testing.Platform.
/// </summary>
internal sealed class MtpTestFramework : ITestFramework, IDataProducer
{
    /// <summary>
    ///     Resolved framework semantic version read once from assembly metadata.
    /// </summary>
    private static readonly string ResolvedFrameworkVersion = ResolveFrameworkVersion();

    /// <summary>
    ///     Runner factory creating the session-scoped verification runner.
    /// </summary>
    private readonly Func<VerificationRunner> _runnerFactory;

    /// <summary>
    ///     Runtime execution options.
    /// </summary>
    private readonly RunOptions _options;

    /// <summary>
    ///     Active session runner created in <see cref="CreateTestSessionAsync" />.
    /// </summary>
    private VerificationRunner? _runner;

    /// <summary>
    ///     Creates an MTP test framework adapter backed by <paramref name="runnerFactory" /> and <paramref name="options" />.
    /// </summary>
    /// <param name="runnerFactory">Factory creating the verification runner for the test session.</param>
    /// <param name="options">Execution tuning options.</param>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="runnerFactory" /> or <paramref name="options" /> is <see langword="null" />.
    /// </exception>
    public MtpTestFramework(Func<VerificationRunner> runnerFactory, RunOptions options)
    {
        _runnerFactory = runnerFactory ?? throw new ArgumentNullException(nameof(runnerFactory));
        _options = options ?? throw new ArgumentNullException(nameof(options));
    }

    /// <inheritdoc />
    public string Uid => "LiteNova.LiteVerify";

    /// <inheritdoc />
    public string Version => FrameworkVersion;

    /// <inheritdoc />
    public string DisplayName => "LiteVerify";

    /// <inheritdoc />
    public string Description => "Zero-reflection NativeAOT verification, simulation, and SMT theorem framework.";

    /// <inheritdoc />
    public Type[] DataTypesProduced => [typeof(TestNodeUpdateMessage)];

    /// <summary>
    ///     Resolved semantic version reported by LiteVerify MTP extensions.
    /// </summary>
    internal static string FrameworkVersion => ResolvedFrameworkVersion;

    /// <inheritdoc />
    public Task<bool> IsEnabledAsync()
    {
        return Task.FromResult(true);
    }

    /// <inheritdoc />
    public Task<CreateTestSessionResult> CreateTestSessionAsync(CreateTestSessionContext context)
    {
        _runner = _runnerFactory();
        return Task.FromResult(new CreateTestSessionResult { IsSuccess = true });
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="context" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     Thrown when <see cref="CreateTestSessionAsync" /> has not been called before executing a request.
    /// </exception>
    public async Task ExecuteRequestAsync(ExecuteRequestContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var runner = _runner ?? throw new InvalidOperationException("Test session has not been created.");

        try
        {
            var allDescriptors = ApplyRunOptionsFilters(runner.Discover(), _options);

            switch (context.Request)
            {
                case DiscoverTestExecutionRequest discoverRequest:
                    foreach (var descriptor in FilterDescriptors(allDescriptors, discoverRequest.Filter))
                    {
                        var node = MtpNodeMapper.CreateDiscoveredNode(descriptor);
                        await context.MessageBus
                            .PublishAsync(this, new TestNodeUpdateMessage(discoverRequest.Session.SessionUid, node))
                            .ConfigureAwait(false);
                    }

                    break;

                case RunTestExecutionRequest runRequest:
                    var selected = FilterDescriptors(allDescriptors, runRequest.Filter);
                    var reports = await runner.RunAsync(
                        selected,
                        _options,
                        onStarting: async descriptor =>
                        {
                            var node = MtpNodeMapper.CreateInProgressNode(descriptor);
                            await context.MessageBus
                                .PublishAsync(this, new TestNodeUpdateMessage(runRequest.Session.SessionUid, node))
                                .ConfigureAwait(false);
                        },
                        onCompleted: async report =>
                        {
                            var node = MtpNodeMapper.CreateCompletedNode(report);
                            await context.MessageBus
                                .PublishAsync(this, new TestNodeUpdateMessage(runRequest.Session.SessionUid, node))
                                .ConfigureAwait(false);
                        },
                        cancellationToken: context.CancellationToken).ConfigureAwait(false);

                    if (!string.IsNullOrWhiteSpace(_options.ReportJsonPath))
                    {
                        VerificationReportWriter.Write(_options.ReportJsonPath, reports);
                    }

                    if (_options.SlowestCount > 0 && reports.Count > 0)
                    {
                        var top = reports
                            .OrderByDescending(r => r.Duration)
                            .Take(_options.SlowestCount);
                        Console.WriteLine($"Slowest {Math.Min(_options.SlowestCount, reports.Count)} test(s):");
                        foreach (var report in top)
                        {
                            Console.WriteLine($"  {report.Duration.TotalMilliseconds,8:F2} ms  {report.Descriptor.Id}");
                        }
                    }

                    break;
            }
        }
        finally
        {
            context.Complete();
        }
    }

    /// <inheritdoc />
    public async Task<CloseTestSessionResult> CloseTestSessionAsync(CloseTestSessionContext context)
    {
        if (_runner is not null)
        {
            await _runner.DisposeAsync().ConfigureAwait(false);
            _runner = null;
        }

        return new CloseTestSessionResult { IsSuccess = true };
    }

    /// <summary>
    ///     Applies consumer-agnostic <see cref="RunOptions" /> CLI filters (<c>--filter</c>, <c>--filter-not</c>,
    ///     <c>--tag</c>, <c>--exclude-tag</c>, <c>--kind</c>) and deterministic sharding (<c>--shard</c>).
    /// </summary>
    /// <param name="descriptors">All discovered descriptors.</param>
    /// <param name="options">Active run options.</param>
    /// <returns>The filtered and optionally sharded descriptors.</returns>
    private static IReadOnlyList<TestDescriptor> ApplyRunOptionsFilters(
        IReadOnlyList<TestDescriptor> descriptors,
        RunOptions options)
    {
        var hasSharding = options.ShardIndex is { } shardIndex &&
            options.ShardCount is { } shardCount &&
            shardCount >= 1 &&
            shardIndex >= 1 &&
            shardIndex <= shardCount;

        if (options.NameFilters.Count == 0 &&
            options.ExcludeNameFilters.Count == 0 &&
            options.TagFilters.Count == 0 &&
            options.ExcludeTagFilters.Count == 0 &&
            options.KindFilters.Count == 0 &&
            !hasSharding)
        {
            return descriptors;
        }

        var matched = new List<TestDescriptor>(descriptors.Count);
        foreach (var descriptor in descriptors)
        {
            if (options.KindFilters.Count > 0 && !options.KindFilters.Contains(descriptor.Kind))
            {
                continue;
            }

            if (options.TagFilters.Count > 0 && !HasAnyTag(descriptor.Tags, options.TagFilters))
            {
                continue;
            }

            if (options.ExcludeTagFilters.Count > 0 && HasAnyTag(descriptor.Tags, options.ExcludeTagFilters))
            {
                continue;
            }

            if (options.NameFilters.Count > 0 && !MatchesAnyPattern(descriptor, options.NameFilters))
            {
                continue;
            }

            if (options.ExcludeNameFilters.Count > 0 && MatchesAnyPattern(descriptor, options.ExcludeNameFilters))
            {
                continue;
            }

            matched.Add(descriptor);
        }

        if (options.ShardIndex is { } activeIndex &&
            options.ShardCount is { } activeCount &&
            activeCount >= 1 &&
            activeIndex >= 1 &&
            activeIndex <= activeCount)
        {
            matched.Sort(static (left, right) => string.Compare(left.Id.Value, right.Id.Value, StringComparison.Ordinal));
            var sharded = new List<TestDescriptor>((matched.Count / activeCount) + 1);
            for (var i = 0; i < matched.Count; i++)
            {
                if (i % activeCount == activeIndex - 1)
                {
                    sharded.Add(matched[i]);
                }
            }

            return sharded;
        }

        return matched;
    }

    /// <summary>
    ///     Determines whether a descriptor carries at least one requested classification tag.
    /// </summary>
    /// <param name="descriptorTags">Tags on the descriptor.</param>
    /// <param name="requestedTags">Tags passed via <c>--tag</c>.</param>
    /// <returns><see langword="true" /> when a tag matches.</returns>
    private static bool HasAnyTag(IReadOnlyList<string> descriptorTags, IReadOnlyList<string> requestedTags)
    {
        foreach (var requested in requestedTags)
        {
            foreach (var tag in descriptorTags)
            {
                if (string.Equals(tag, requested, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    ///     Determines whether a descriptor matches at least one substring or <c>*</c> wildcard pattern.
    /// </summary>
    /// <param name="descriptor">The descriptor.</param>
    /// <param name="patterns">Patterns supplied via <c>--filter</c>.</param>
    /// <returns><see langword="true" /> when matched.</returns>
    private static bool MatchesAnyPattern(TestDescriptor descriptor, IReadOnlyList<string> patterns)
    {
        var fullName = $"{descriptor.AssemblyFullName} {descriptor.Id.Value} {descriptor.DisplayName}";
        foreach (var pattern in patterns)
        {
            if (MatchesWildcard(fullName, pattern))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    ///     Performs zero-allocation, zero-regex case-insensitive substring or <c>*</c> wildcard matching.
    /// </summary>
    /// <param name="text">The haystack text.</param>
    /// <param name="pattern">The pattern (substring when no wildcard is present).</param>
    /// <returns><see langword="true" /> when matched.</returns>
    private static bool MatchesWildcard(string text, string pattern)
    {
        var textSpan = text.AsSpan();
        var patternSpan = pattern.AsSpan();

        if (!patternSpan.Contains('*'))
        {
            return textSpan.Contains(patternSpan, StringComparison.OrdinalIgnoreCase);
        }

        var textIndex = 0;
        var patternIndex = 0;

        while (patternIndex < patternSpan.Length)
        {
            while (patternIndex < patternSpan.Length && patternSpan[patternIndex] == '*')
            {
                patternIndex++;
            }

            if (patternIndex >= patternSpan.Length)
            {
                return true;
            }

            var segmentStart = patternIndex;
            while (patternIndex < patternSpan.Length && patternSpan[patternIndex] != '*')
            {
                patternIndex++;
            }

            var segment = patternSpan[segmentStart..patternIndex];
            var found = textSpan[textIndex..].IndexOf(segment, StringComparison.OrdinalIgnoreCase);
            if (found < 0)
            {
                return false;
            }

            textIndex += found + segment.Length;
        }

        return true;
    }

    /// <summary>
    ///     Applies MTP discovery or execution filters without reflection.
    /// </summary>
    /// <param name="descriptors">All discovered descriptors.</param>
    /// <param name="filter">The MTP execution filter.</param>
    /// <returns>The matching descriptors.</returns>
    private static IReadOnlyList<TestDescriptor> FilterDescriptors(
        IReadOnlyList<TestDescriptor> descriptors,
        ITestExecutionFilter? filter)
    {
        if (filter is null || filter is NopFilter)
        {
            return descriptors;
        }

        if (filter is TestNodeUidListFilter uidFilter)
        {
            var allowed = new HashSet<string>(uidFilter.TestNodeUids.Select(uid => uid.Value), StringComparer.Ordinal);
            return [.. descriptors.Where(d => allowed.Contains(d.Id.Value))];
        }

#pragma warning disable TPEXP
        if (filter is TreeNodeFilter treeFilter)
        {
            var matched = new List<TestDescriptor>(descriptors.Count);
            foreach (var d in descriptors)
            {
                var asm = string.IsNullOrEmpty(d.AssemblyName) ? d.AssemblyFullName : d.AssemblyName;
                var path = string.IsNullOrEmpty(d.Namespace)
                    ? $"/{asm}/{d.TypeName}/{d.MethodName}"
                    : $"/{asm}/{d.Namespace}/{d.TypeName}/{d.MethodName}";
                var bag = new PropertyBag();
                foreach (var tag in d.Tags)
                {
                    bag.Add(new TestMetadataProperty("tag", tag));
                }

                if (treeFilter.MatchesFilter(path, bag))
                {
                    matched.Add(d);
                }
            }

            return matched;
        }
#pragma warning restore TPEXP

        return descriptors;
    }

    /// <summary>
    ///     Reads the semantic version from this assembly's informational version attribute, stripping build metadata.
    /// </summary>
    /// <returns>The semantic version string reported to Microsoft.Testing.Platform.</returns>
    private static string ResolveFrameworkVersion()
    {
        var informational = typeof(MtpTestFramework).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (string.IsNullOrWhiteSpace(informational))
        {
            return typeof(MtpTestFramework).Assembly.GetName().Version?.ToString(3) ?? "0.1.0";
        }

        var plusIndex = informational.IndexOf('+', StringComparison.Ordinal);
        return plusIndex > 0 ? informational[..plusIndex] : informational;
    }
}
