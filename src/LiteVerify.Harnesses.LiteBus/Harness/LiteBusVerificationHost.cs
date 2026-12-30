using LiteBus.Commands.Abstractions;
using LiteBus.Events.Abstractions;
using LiteBus.Queries.Abstractions;
using LiteVerify.Abstractions.Determinism;
using LiteVerify.Harnesses.LiteBus.Outbox;
using LiteVerify.Harnesses.LiteBus.Recurring;
using Microsoft.Extensions.DependencyInjection;

namespace LiteVerify.Harnesses.LiteBus.Harness;

/// <summary>
///     Scope-safe, deterministic in-process verification host driving LiteBus commands, queries, events,
///     outbox stepping, and recurring jobs over one composed <see cref="IServiceProvider" /> and virtual clock.
/// </summary>
/// <remarks>
///     <para>
///         Every <see cref="SendAsync{TCommand}(TCommand, CommandMediationSettings?, CancellationToken)" />,
///         <see cref="QueryAsync{TQuery, TResult}" />, and <see cref="PublishAsync{TEvent}" /> call executes
///         synchronously in-process inside a fresh <see cref="AsyncServiceScope" />, mirroring production per-request
///         lifetime without relying on background polling loops.
///     </para>
///     <para>
///         When <c>clock</c> is supplied to the constructor (or a <see cref="SimulatedClock" /> is registered in
///         <see cref="Services" />), the host shares that virtual clock with both <see cref="Outbox" /> and
///         <see cref="Recurring" /> so retry backoff and scheduled command passes advance deterministically without
///         wall-clock waits.
///     </para>
///     <para>
///         This harness targets JIT test hosts because LiteBus mediation and dependency-injection hosting rely on
///         runtime composition rather than NativeAOT trimming.
///     </para>
/// </remarks>
public sealed class LiteBusVerificationHost : IAsyncDisposable
{
    /// <summary>
    ///     Backing DI service provider.
    /// </summary>
    private readonly IServiceProvider _services;

    /// <summary>
    ///     Whether this host owns disposing <see cref="_services" />.
    /// </summary>
    private readonly bool _ownsProvider;

    /// <summary>
    ///     Tracks whether disposal has already executed.
    /// </summary>
    private int _disposed;

    /// <summary>
    ///     Creates a verification host over <paramref name="services" /> and pairs it with <see cref="Outbox" /> and
    ///     <see cref="Recurring" /> drivers.
    /// </summary>
    /// <param name="services">The composed application service provider.</param>
    /// <param name="clock">Optional virtual clock registered as the host's <see cref="TimeProvider" />.</param>
    /// <param name="ownsProvider">Whether disposing this host also disposes <paramref name="services" />.</param>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="services" /> is <see langword="null" />.
    /// </exception>
    public LiteBusVerificationHost(
        IServiceProvider services,
        SimulatedClock? clock = null,
        bool ownsProvider = true)
    {
        _services = services ?? throw new ArgumentNullException(nameof(services));
        Clock = clock ?? services.GetService<SimulatedClock>();
        _ownsProvider = ownsProvider;
        Outbox = new OutboxDriver(_services, Clock);
        Recurring = new RecurringJobDriver(_services, Clock, Outbox);
    }

    /// <summary>
    ///     Backing service provider.
    /// </summary>
    public IServiceProvider Services => _services;

    /// <summary>
    ///     Virtual clock backing this host, when registered.
    /// </summary>
    public SimulatedClock? Clock { get; }

    /// <summary>
    ///     Synchronous deterministic outbox driver.
    /// </summary>
    public OutboxDriver Outbox { get; }

    /// <summary>
    ///     Synchronous deterministic recurring command driver.
    /// </summary>
    public RecurringJobDriver Recurring { get; }

    /// <summary>
    ///     Sends a command inside a fresh DI scope matching production request lifetime.
    /// </summary>
    /// <typeparam name="TCommand">The command type.</typeparam>
    /// <param name="command">The command instance.</param>
    /// <param name="settings">Optional LiteBus mediation settings (such as identity or tags).</param>
    /// <param name="cancellationToken">Token observed while mediating the command.</param>
    /// <returns>Completes when command mediation and scope disposal finish.</returns>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="command" /> is <see langword="null" />.
    /// </exception>
    public async ValueTask SendAsync<TCommand>(
        TCommand command,
        CommandMediationSettings? settings = null,
        CancellationToken cancellationToken = default)
        where TCommand : ICommand
    {
        ArgumentNullException.ThrowIfNull(command);
        var scope = _services.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            var mediator = scope.ServiceProvider.GetRequiredService<ICommandMediator>();
            await mediator.SendAsync(command, settings, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    ///     Sends a command returning <typeparamref name="TResult" /> inside a fresh DI scope without requiring
    ///     callers to repeat the command type argument.
    /// </summary>
    /// <typeparam name="TResult">The command result type.</typeparam>
    /// <param name="command">The command instance.</param>
    /// <param name="cancellationToken">Token observed while mediating the command.</param>
    /// <returns>The command result.</returns>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="command" /> is <see langword="null" />.
    /// </exception>
    public async ValueTask<TResult> SendAsync<TResult>(
        ICommand<TResult> command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        var scope = _services.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            var mediator = scope.ServiceProvider.GetRequiredService<ICommandMediator>();
            return await mediator.SendAsync(command, commandMediationSettings: null, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    ///     Sends a command returning <typeparamref name="TResult" /> inside a fresh DI scope.
    /// </summary>
    /// <typeparam name="TCommand">The command type.</typeparam>
    /// <typeparam name="TResult">The command result type.</typeparam>
    /// <param name="command">The command instance.</param>
    /// <param name="settings">Optional LiteBus mediation settings.</param>
    /// <param name="cancellationToken">Token observed while mediating the command.</param>
    /// <returns>The command result.</returns>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="command" /> is <see langword="null" />.
    /// </exception>
    public async ValueTask<TResult> SendAsync<TCommand, TResult>(
        TCommand command,
        CommandMediationSettings? settings = null,
        CancellationToken cancellationToken = default)
        where TCommand : ICommand<TResult>
    {
        ArgumentNullException.ThrowIfNull(command);
        var scope = _services.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            var mediator = scope.ServiceProvider.GetRequiredService<ICommandMediator>();
            return await mediator.SendAsync(command, settings, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    ///     Executes a query inside a fresh DI scope without requiring callers to repeat the query type argument.
    /// </summary>
    /// <typeparam name="TResult">The query result type.</typeparam>
    /// <param name="query">The query instance.</param>
    /// <param name="cancellationToken">Token observed while mediating the query.</param>
    /// <returns>The query result.</returns>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="query" /> is <see langword="null" />.
    /// </exception>
    public async ValueTask<TResult> QueryAsync<TResult>(
        IQuery<TResult> query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        var scope = _services.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            var mediator = scope.ServiceProvider.GetRequiredService<IQueryMediator>();
            return await mediator.QueryAsync(query, queryMediationSettings: null, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    ///     Executes a query inside a fresh DI scope.
    /// </summary>
    /// <typeparam name="TQuery">The query type.</typeparam>
    /// <typeparam name="TResult">The query result type.</typeparam>
    /// <param name="query">The query instance.</param>
    /// <param name="settings">Optional LiteBus query mediation settings.</param>
    /// <param name="cancellationToken">Token observed while mediating the query.</param>
    /// <returns>The query result.</returns>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="query" /> is <see langword="null" />.
    /// </exception>
    public async ValueTask<TResult> QueryAsync<TQuery, TResult>(
        TQuery query,
        QueryMediationSettings? settings = null,
        CancellationToken cancellationToken = default)
        where TQuery : IQuery<TResult>
    {
        ArgumentNullException.ThrowIfNull(query);
        var scope = _services.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            var mediator = scope.ServiceProvider.GetRequiredService<IQueryMediator>();
            return await mediator.QueryAsync(query, settings, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    ///     Publishes an event inside a fresh DI scope.
    /// </summary>
    /// <typeparam name="TEvent">The event type.</typeparam>
    /// <param name="message">The event instance.</param>
    /// <param name="settings">Optional LiteBus event mediation settings.</param>
    /// <param name="cancellationToken">Token observed while publishing the event.</param>
    /// <returns>Completes when event publication and scope disposal finish.</returns>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="message" /> is <see langword="null" />.
    /// </exception>
    public async ValueTask PublishAsync<TEvent>(
        TEvent message,
        EventMediationSettings? settings = null,
        CancellationToken cancellationToken = default)
        where TEvent : IEvent
    {
        ArgumentNullException.ThrowIfNull(message);
        var scope = _services.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            var mediator = scope.ServiceProvider.GetRequiredService<IEventMediator>();
            await mediator.PublishAsync(message, settings, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    ///     Disposes the owned service provider when <c>ownsProvider</c> is <see langword="true" />.
    /// </summary>
    /// <returns>Completes once owned service provider disposal finishes.</returns>
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        if (!_ownsProvider)
        {
            return;
        }

        if (_services is IAsyncDisposable asyncDisposable)
        {
            await asyncDisposable.DisposeAsync().ConfigureAwait(false);
        }
        else if (_services is IDisposable disposable)
        {
            disposable.Dispose();
        }
    }
}
