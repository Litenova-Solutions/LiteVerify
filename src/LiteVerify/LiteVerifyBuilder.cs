using LiteVerify.Abstractions.Discovery;
using LiteVerify.Abstractions.Fixtures;
using LiteVerify.Execution;
using LiteVerify.Fixtures;

namespace LiteVerify;

/// <summary>
///     Composition builder assembling zero-reflection manifests, fixtures, and adapter services into a
///     <see cref="VerificationRunner" />.
/// </summary>
/// <remarks>
///     Register compile-time manifests via the generated <c>AddGeneratedManifest()</c> extension method and add
///     optional fixture, solver, or harness adapters before calling <see cref="Build" /> or passing the builder to
///     <c>LiteVerifyApplication.RunAsync</c>.
///     <see cref="LiteVerifyBuilder" /> is not thread-safe and is intended for single-threaded startup composition.
/// </remarks>
/// <example>
///     <code>
///     var builder = new LiteVerifyBuilder();
///     builder.AddManifest(manifest);
///     builder.RegisterFixture&lt;MyFixture, MyState&gt;(() =&gt; new MyFixture());
///     builder.Options = new RunOptions { MaxConcurrency = 4, FailFast = true };
///
///     await using var runner = builder.Build();
///     var reports = await runner.RunAsync(runner.Discover());
///     </code>
/// </example>
public sealed class LiteVerifyBuilder
{
    /// <summary>
    ///     Registered verification manifests.
    /// </summary>
    private readonly List<IVerificationManifest> _manifests = [];

    /// <summary>
    ///     Registered fixture factories keyed by concrete fixture type.
    /// </summary>
    private readonly Dictionary<Type, Func<IFixtureRegistry, IAsyncDisposable>> _fixtureFactories = [];

    /// <summary>
    ///     Registered typed service factories keyed by exact service contract type.
    /// </summary>
    private readonly Dictionary<Type, Func<object>> _serviceFactories = [];

    /// <summary>
    ///     Session-scoped resources disposed automatically when the built runner is disposed.
    /// </summary>
    private readonly List<IAsyncDisposable> _sessionResources = [];

    /// <summary>
    ///     Default run options for the built runner.
    /// </summary>
    public RunOptions Options { get; set; } = new();

    /// <summary>
    ///     Registers a session-scoped resource disposed automatically when the verification session ends.
    /// </summary>
    /// <remarks>
    ///     Session resources are disposed in reverse order after all leased fixtures have completed teardown.
    /// </remarks>
    /// <param name="resource">The resource to dispose at session teardown.</param>
    /// <returns>This builder for fluent composition.</returns>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="resource" /> is <see langword="null" />.
    /// </exception>
    public LiteVerifyBuilder RegisterSessionResource(IAsyncDisposable resource)
    {
        ArgumentNullException.ThrowIfNull(resource);
        _sessionResources.Add(resource);
        return this;
    }

    /// <summary>
    ///     Registers a compiled <see cref="IVerificationManifest" />.
    /// </summary>
    /// <param name="manifest">The manifest to register.</param>
    /// <returns>This builder for fluent composition.</returns>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="manifest" /> is <see langword="null" />.
    /// </exception>
    public LiteVerifyBuilder AddManifest(IVerificationManifest manifest)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        _manifests.Add(manifest);
        return this;
    }

    /// <summary>
    ///     Registers a fixture factory for <typeparamref name="TFixture" />.
    /// </summary>
    /// <typeparam name="TFixture">The concrete fixture type.</typeparam>
    /// <typeparam name="TState">The fixture state type.</typeparam>
    /// <param name="factory">The factory creating the fixture instance on first use.</param>
    /// <returns>This builder for fluent composition.</returns>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="factory" /> is <see langword="null" />.
    /// </exception>
    public LiteVerifyBuilder RegisterFixture<TFixture, TState>(Func<TFixture> factory)
        where TFixture : ITestFixture<TState>
    {
        ArgumentNullException.ThrowIfNull(factory);
        _fixtureFactories[typeof(TFixture)] = _ => factory();
        return this;
    }

    /// <summary>
    ///     Registers a fixture factory for <typeparamref name="TFixture" /> that receives the session
    ///     <see cref="IFixtureRegistry" /> for composing dependent fixtures.
    /// </summary>
    /// <typeparam name="TFixture">The concrete fixture type.</typeparam>
    /// <typeparam name="TState">The fixture state type.</typeparam>
    /// <param name="factory">The factory creating the fixture instance on first use.</param>
    /// <returns>This builder for fluent composition.</returns>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="factory" /> is <see langword="null" />.
    /// </exception>
    public LiteVerifyBuilder RegisterFixture<TFixture, TState>(Func<IFixtureRegistry, TFixture> factory)
        where TFixture : ITestFixture<TState>
    {
        ArgumentNullException.ThrowIfNull(factory);
        _fixtureFactories[typeof(TFixture)] = registry => factory(registry);
        return this;
    }

    /// <summary>
    ///     Registers a transient or shared service factory accessible to tests and adapters via
    ///     <see cref="Abstractions.Execution.TestExecutionContext.GetRequiredService{TService}" />.
    /// </summary>
    /// <typeparam name="TService">The service type.</typeparam>
    /// <param name="factory">The factory creating or returning the service instance.</param>
    /// <returns>This builder for fluent composition.</returns>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="factory" /> is <see langword="null" />.
    /// </exception>
    public LiteVerifyBuilder RegisterService<TService>(Func<TService> factory)
        where TService : class
    {
        ArgumentNullException.ThrowIfNull(factory);
        _serviceFactories[typeof(TService)] = () => factory();
        return this;
    }

    /// <summary>
    ///     Builds a <see cref="VerificationRunner" /> over the registered manifests, fixtures, and services.
    /// </summary>
    /// <returns>The configured verification runner.</returns>
    public VerificationRunner Build()
    {
        var fixtures = new FixtureRegistry(
            new Dictionary<Type, Func<IFixtureRegistry, IAsyncDisposable>>(_fixtureFactories));
        var services = new Dictionary<Type, Func<object>>(_serviceFactories);
        return new VerificationRunner([.. _manifests], fixtures, services, [.. _sessionResources]);
    }
}
