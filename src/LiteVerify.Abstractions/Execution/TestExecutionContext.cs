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
    ///     Initializes a new instance of the <see cref="TestExecutionContext" /> class.
    /// </summary>
    /// <param name="fixtures">The session fixture registry.</param>
    /// <param name="rootSeed">The root seed for deterministic runs.</param>
    /// <param name="trace">The active trace sink.</param>
    /// <param name="serviceFactories">Typed service factories registered by adapter packages.</param>
    /// <param name="cancellationToken">Cancels execution.</param>
    public TestExecutionContext(
        IFixtureRegistry fixtures,
        Seed rootSeed,
        ITraceSink trace,
        IReadOnlyDictionary<Type, Func<object>> serviceFactories,
        CancellationToken cancellationToken)
    {
        Fixtures = fixtures ?? throw new ArgumentNullException(nameof(fixtures));
        RootSeed = rootSeed;
        Trace = trace ?? throw new ArgumentNullException(nameof(trace));
        _serviceFactories = serviceFactories ?? throw new ArgumentNullException(nameof(serviceFactories));
        CancellationToken = cancellationToken;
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
    ///     Active property context when running a <c>[Property]</c> case.
    /// </summary>
    public PropertyContext? Property { get; set; }

    /// <summary>
    ///     Active simulation context when running a <c>[Simulation]</c> universe.
    /// </summary>
    public SimulationContext? Simulation { get; set; }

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
