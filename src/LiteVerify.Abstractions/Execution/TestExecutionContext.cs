using LiteVerify.Abstractions.Determinism;
using LiteVerify.Abstractions.Fixtures;
using LiteVerify.Abstractions.Outcomes;

namespace LiteVerify.Abstractions.Execution;

/// <summary>
///     Runtime context passed by the runner into each source-generated test invocation delegate.
/// </summary>
public sealed class TestExecutionContext
{
    /// <summary>
    ///     Stores optional service factories keyed by exact contract type (zero reflection).
    /// </summary>
    private readonly IReadOnlyDictionary<Type, Func<object>> _serviceFactories;

    /// <summary>
    ///     Synchronizes log and artifact writes from concurrent test tasks.
    /// </summary>
    private readonly Lock _sync = new();

    /// <summary>
    ///     Recorded diagnostic log lines for this execution.
    /// </summary>
    private readonly List<string> _logs = [];

    /// <summary>
    ///     Attached failure or diagnostic artifacts for this execution.
    /// </summary>
    private readonly List<TestArtifact> _artifacts = [];

    /// <summary>
    ///     Creates a runtime execution context for one verification invocation.
    /// </summary>
    /// <param name="fixtures">The session fixture registry.</param>
    /// <param name="rootSeed">The root seed for deterministic runs.</param>
    /// <param name="trace">The active trace sink.</param>
    /// <param name="serviceFactories">Typed service factories registered by adapter packages.</param>
    /// <param name="cancellationToken">Cancels the running verification item when signaled.</param>
    /// <param name="clock">Optional deterministic clock exposed to the verification method.</param>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="fixtures" />, <paramref name="trace" />, or
    ///     <paramref name="serviceFactories" /> is <see langword="null" />.
    /// </exception>
    public TestExecutionContext(
        IFixtureRegistry fixtures,
        Seed rootSeed,
        ITraceSink trace,
        IReadOnlyDictionary<Type, Func<object>> serviceFactories,
        CancellationToken cancellationToken,
        SimulatedClock? clock = null)
    {
        Fixtures = fixtures ?? throw new ArgumentNullException(nameof(fixtures));
        RootSeed = rootSeed;
        Trace = trace ?? throw new ArgumentNullException(nameof(trace));
        _serviceFactories = serviceFactories ?? throw new ArgumentNullException(nameof(serviceFactories));
        CancellationToken = cancellationToken;
        Clock = clock;
    }

    /// <summary>
    ///     Session fixture registry.
    /// </summary>
    public IFixtureRegistry Fixtures { get; }

    /// <summary>
    ///     Deterministic root seed for this run.
    /// </summary>
    public Seed RootSeed { get; }

    /// <summary>
    ///     Structured trace sink for this run.
    /// </summary>
    public ITraceSink Trace { get; }

    /// <summary>
    ///     Cancellation token governing this execution.
    /// </summary>
    public CancellationToken CancellationToken { get; }

    /// <summary>
    ///     Deterministic virtual clock initialized for this execution, when provided by the runner.
    /// </summary>
    public SimulatedClock? Clock { get; }

    /// <summary>
    ///     Active property context when running a <c>[Property]</c> case.
    /// </summary>
    public PropertyContext? Property { get; set; }

    /// <summary>
    ///     Active simulation context when running a <c>[Simulation]</c> universe.
    /// </summary>
    public SimulationContext? Simulation { get; set; }

    /// <summary>
    ///     Snapshot of diagnostic log lines recorded via <see cref="Log" />.
    /// </summary>
    public IReadOnlyList<string> Logs
    {
        get
        {
            lock (_sync)
            {
                return [.. _logs];
            }
        }
    }

    /// <summary>
    ///     Snapshot of diagnostic artifacts attached via <see cref="AttachFile" /> or <see cref="AttachText" />.
    /// </summary>
    public IReadOnlyList<TestArtifact> Artifacts
    {
        get
        {
            lock (_sync)
            {
                return [.. _artifacts];
            }
        }
    }

    /// <summary>
    ///     Records a diagnostic log line included in failure output and structured reports.
    /// </summary>
    /// <param name="message">The log line text.</param>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="message" /> is <see langword="null" />.
    /// </exception>
    public void Log(string message)
    {
        ArgumentNullException.ThrowIfNull(message);
        lock (_sync)
        {
            _logs.Add(message);
        }
    }

    /// <summary>
    ///     Attaches an existing file on disk as a diagnostic artifact on this execution.
    /// </summary>
    /// <param name="name">Display name for the artifact.</param>
    /// <param name="filePath">Path to the existing file.</param>
    /// <param name="description">Optional description.</param>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="name" /> or <paramref name="filePath" /> is <see langword="null" />, empty,
    ///     or whitespace.
    /// </exception>
    public void AttachFile(string name, string filePath, string? description = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        lock (_sync)
        {
            _artifacts.Add(new TestArtifact
            {
                Name = name.Trim(),
                FilePath = filePath,
                Description = description,
            });
        }
    }

    /// <summary>
    ///     Attaches inline diagnostic text (such as a serialized ledger or diff) as a named artifact.
    /// </summary>
    /// <param name="name">Display name for the artifact.</param>
    /// <param name="content">The text content.</param>
    /// <param name="description">Optional description.</param>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="name" /> is <see langword="null" />, empty, or whitespace.
    /// </exception>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="content" /> is <see langword="null" />.
    /// </exception>
    public void AttachText(string name, string content, string? description = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(content);
        lock (_sync)
        {
            _artifacts.Add(new TestArtifact
            {
                Name = name.Trim(),
                TextContent = content,
                Description = description,
            });
        }
    }

    /// <summary>
    ///     Resolves a typed service (for example, an <c>SmtSolver</c>) registered by an adapter package.
    /// </summary>
    /// <typeparam name="TService">The service type to resolve.</typeparam>
    /// <returns>The created or shared service instance.</returns>
    /// <exception cref="InvalidOperationException">
    ///     Thrown when no factory for <typeparamref name="TService" /> was registered on the builder.
    /// </exception>
    public TService GetRequiredService<TService>()
        where TService : class
    {
        if (_serviceFactories.TryGetValue(typeof(TService), out var factory))
        {
            return (TService)factory();
        }

        throw new InvalidOperationException(
            $"No service of type '{typeof(TService).FullName}' is registered in LiteVerifyBuilder.");
    }
}
