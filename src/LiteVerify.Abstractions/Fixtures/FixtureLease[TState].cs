namespace LiteVerify.Abstractions.Fixtures;

/// <summary>
///     Scoped handle to an isolated fixture state, releasing or rolling back resources on disposal.
/// </summary>
/// <remarks>
///     <see cref="DisposeAsync" /> is idempotent and invokes the release callback at most once. When injected into
///     a test method via <see cref="Attributes.UseFixtureAttribute{TFixture}" />, the runner disposes the lease
///     automatically after the test completes.
/// </remarks>
/// <typeparam name="TState">The fixture state type exposed to tests.</typeparam>
public sealed class FixtureLease<TState> : IAsyncDisposable
{
    /// <summary>
    ///     Disposal callback releasing or resetting the underlying resource.
    /// </summary>
    private readonly Func<ValueTask> _releaseAsync;

    /// <summary>
    ///     Tracks whether disposal has already executed.
    /// </summary>
    private int _disposed;

    /// <summary>
    ///     Initializes a new instance of the <see cref="FixtureLease{TState}" /> class.
    /// </summary>
    /// <param name="state">The leased isolated state.</param>
    /// <param name="isolation">The isolation mode backing this lease.</param>
    /// <param name="releaseAsync">The asynchronous cleanup delegate.</param>
    public FixtureLease(TState state, IsolationMode isolation, Func<ValueTask> releaseAsync)
    {
        State = state;
        Isolation = isolation;
        _releaseAsync = releaseAsync ?? throw new ArgumentNullException(nameof(releaseAsync));
    }

    /// <summary>
    ///     Isolated fixture state for the current test.
    /// </summary>
    public TState State { get; }

    /// <summary>
    ///     Isolation mode backing this lease.
    /// </summary>
    public IsolationMode Isolation { get; }

    /// <summary>
    ///     Releases, rolls back, or returns the leased fixture resource.
    /// </summary>
    /// <returns>A task representing cleanup completion.</returns>
    public ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return ValueTask.CompletedTask;
        }

        return _releaseAsync();
    }
}
