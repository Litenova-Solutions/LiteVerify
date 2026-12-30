using LiteBus.Messaging.Abstractions;
using LiteBus.Messaging.Abstractions.Processing;
using LiteBus.Outbox.Abstractions;
using LiteVerify.Abstractions.Assertions;
using LiteVerify.Abstractions.Determinism;
using Microsoft.Extensions.DependencyInjection;

namespace LiteVerify.Harnesses.LiteBus.Outbox;

/// <summary>
///     Synchronous, deterministic outbox controller replacing background polling loops and <c>Task.Delay</c>
///     waits with explicit one-hop delivery, full drain, real-envelope redelivery, and retry-exhaustion stepping.
/// </summary>
/// <remarks>
///     Each operation runs inside a fresh <see cref="AsyncServiceScope" /> resolved from the host's
///     <see cref="IServiceProvider" />. When a <see cref="SimulatedClock" /> is provided, retry and backoff stepping
///     advances virtual time deterministically without sleeping.
/// </remarks>
public sealed class OutboxDriver
{
    /// <summary>
    ///     Default page size used when querying stored envelopes.
    /// </summary>
    private const int DefaultPageSize = 200;

    /// <summary>
    ///     Service provider resolving scoped <see cref="IOutboxProcessor" /> and <see cref="IOutboxManager" /> instances.
    /// </summary>
    private readonly IServiceProvider _services;

    /// <summary>
    ///     Optional simulated clock advanced during retry/backoff exhaustion helpers.
    /// </summary>
    private readonly SimulatedClock? _clock;

    /// <summary>
    ///     Creates a synchronous outbox driver bound to <paramref name="services" /> and an optional virtual clock.
    /// </summary>
    /// <param name="services">The host service provider.</param>
    /// <param name="clock">Optional virtual clock backing the host.</param>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="services" /> is <see langword="null" />.
    /// </exception>
    public OutboxDriver(IServiceProvider services, SimulatedClock? clock = null)
    {
        _services = services ?? throw new ArgumentNullException(nameof(services));
        _clock = clock;
    }

    /// <summary>
    ///     Reads stored outbox status counts without mutating any envelope.
    /// </summary>
    /// <param name="cancellationToken">Cancels the query.</param>
    /// <returns>The current status counts.</returns>
    public async ValueTask<OutboxCounts> GetCountsAsync(CancellationToken cancellationToken = default)
    {
        var scope = _services.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            var manager = scope.ServiceProvider.GetRequiredService<IOutboxManager>();
            var raw = await manager.GetStatusCountsAsync(cancellationToken).ConfigureAwait(false);
            return new OutboxCounts
            {
                Pending = Count(raw, OutboxStatus.Pending),
                Publishing = Count(raw, OutboxStatus.Publishing),
                Published = Count(raw, OutboxStatus.Published),
                Failed = Count(raw, OutboxStatus.Failed),
                DeadLettered = Count(raw, OutboxStatus.DeadLettered),
            };
        }
    }

    /// <summary>
    ///     Reads stored outbox envelopes matching the optional status, contract name, and tenant filters.
    /// </summary>
    /// <param name="status">Optional status filter (defaults to <see cref="OutboxStatus.Pending" />).</param>
    /// <param name="contractName">Optional contract name filter.</param>
    /// <param name="tenantId">Optional tenant identifier filter.</param>
    /// <param name="cancellationToken">Cancels the query.</param>
    /// <returns>The matching stored envelopes.</returns>
    public async ValueTask<IReadOnlyList<OutboxEnvelope>> ReadEnvelopesAsync(
        OutboxStatus? status = OutboxStatus.Pending,
        string? contractName = null,
        string? tenantId = null,
        CancellationToken cancellationToken = default)
    {
        var scope = _services.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            var manager = scope.ServiceProvider.GetRequiredService<IOutboxManager>();
            var filter = new OutboxMessageFilter
            {
                Statuses = status is null ? null : [status.Value],
                ContractName = contractName,
                TenantId = tenantId,
            };

            List<OutboxEnvelope> results = [];
            string? cursor = null;

            while (true)
            {
                var page = await manager
                    .QueryAsync(
                        filter,
                        new OutboxMessagePageRequest
                        {
                            PageSize = DefaultPageSize,
                            Cursor = cursor,
                        },
                        cancellationToken)
                    .ConfigureAwait(false);

                if (page.Items.Count == 0)
                {
                    break;
                }

                results.AddRange(page.Items);

                if (!page.HasMore || string.IsNullOrEmpty(page.NextCursor) || string.Equals(cursor, page.NextCursor, StringComparison.Ordinal))
                {
                    break;
                }

                cursor = page.NextCursor;
            }

            return results;
        }
    }

    /// <summary>
    ///     Executes exactly one synchronous <see cref="IMessageProcessor.ProcessPendingAsync" /> pass
    ///     (one hop of outbox delivery) with zero background timers or sleeps.
    /// </summary>
    /// <param name="allowDeadLetters">
    ///     When <see langword="false" />, fails immediately if any envelope entered <see cref="OutboxStatus.DeadLettered" />.
    /// </param>
    /// <param name="cancellationToken">Token observed during processing.</param>
    /// <returns>The processor pass result.</returns>
    /// <exception cref="AssertionException">
    ///     Thrown when <paramref name="allowDeadLetters" /> is <see langword="false" /> and any envelope enters
    ///     <see cref="OutboxStatus.DeadLettered" />.
    /// </exception>
    [AssertionMethod]
    public async ValueTask<ProcessorPassResult> DeliverOneHopAsync(
        bool allowDeadLetters = false,
        CancellationToken cancellationToken = default)
    {
        var scope = _services.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            var processor = scope.ServiceProvider.GetRequiredService<IOutboxProcessor>();
            var pass = await processor.ProcessPendingAsync(cancellationToken).ConfigureAwait(false);

            if (!allowDeadLetters && pass.DeadLetteredCount > 0)
            {
                await AssertNoDeadLettersAsync(cancellationToken).ConfigureAwait(false);
            }

            return pass;
        }
    }

    /// <summary>
    ///     Drains due outbox work synchronously until no pending envelopes remain leaseable or
    ///     <paramref name="maxPasses" /> is reached.
    /// </summary>
    /// <param name="maxPasses">Upper bound guarding against infinite self-re-enqueuing reactions.</param>
    /// <param name="allowDeadLetters">
    ///     When <see langword="false" />, fails immediately if any dead-lettered envelope exists after draining.
    /// </param>
    /// <param name="cancellationToken">Token observed between and during passes.</param>
    /// <returns>A summary of passes executed and remaining counts.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     Thrown when <paramref name="maxPasses" /> is less than or equal to zero.
    /// </exception>
    /// <exception cref="AssertionException">
    ///     Thrown when <paramref name="allowDeadLetters" /> is <see langword="false" /> and any dead-lettered envelope
    ///     exists after draining.
    /// </exception>
    [AssertionMethod]
    public async ValueTask<OutboxDrainSummary> DrainToSettledAsync(
        int maxPasses = 50,
        bool allowDeadLetters = false,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxPasses);

        var passes = 0;
        var totalLeased = 0;
        var totalSucceeded = 0;
        var totalFailed = 0;
        var totalDeadLettered = 0;

        for (var i = 0; i < maxPasses; i++)
        {
            var pass = await DeliverOneHopAsync(allowDeadLetters: true, cancellationToken).ConfigureAwait(false);
            passes++;
            totalLeased += pass.LeasedCount;
            totalSucceeded += pass.SucceededCount;
            totalFailed += pass.FailedCount;
            totalDeadLettered += pass.DeadLetteredCount;

            if (pass.LeasedCount == 0)
            {
                break;
            }
        }

        if (!allowDeadLetters)
        {
            await AssertNoDeadLettersAsync(cancellationToken).ConfigureAwait(false);
        }

        var remaining = await GetCountsAsync(cancellationToken).ConfigureAwait(false);
        return new OutboxDrainSummary
        {
            PassesExecuted = passes,
            TotalLeased = totalLeased,
            TotalSucceeded = totalSucceeded,
            TotalFailed = totalFailed,
            TotalDeadLettered = totalDeadLettered,
            Remaining = remaining,
        };
    }

    /// <summary>
    ///     Loads a real stored outbox envelope by <paramref name="messageId" /> and dispatches it again
    ///     through <see cref="IOutboxDispatcher" /> inside a fresh DI scope to prove at-least-once consumer
    ///     idempotency against the actual serialized row.
    /// </summary>
    /// <param name="messageId">The stored <see cref="OutboxEnvelope.Id" /> to redeliver.</param>
    /// <param name="cancellationToken">Token observed while loading and dispatching the envelope.</param>
    /// <returns>The exact stored envelope that was redelivered.</returns>
    /// <exception cref="AssertionException">
    ///     Thrown when no outbox envelope exists with identifier <paramref name="messageId" />.
    /// </exception>
    public async ValueTask<OutboxEnvelope> RedeliverAsync(
        Guid messageId,
        CancellationToken cancellationToken = default)
    {
        OutboxEnvelope? envelope;
        var readScope = _services.CreateAsyncScope();
        await using (readScope.ConfigureAwait(false))
        {
            var manager = readScope.ServiceProvider.GetRequiredService<IOutboxManager>();
            envelope = await manager.GetMessageAsync(messageId, cancellationToken).ConfigureAwait(false);
        }

        if (envelope is null)
        {
            Expect.Fail($"Expected outbox envelope '{messageId}' to exist for redelivery.");
        }

        await RedeliverEnvelopeAsync(envelope, cancellationToken).ConfigureAwait(false);
        return envelope;
    }

    /// <summary>
    ///     Dispatches a captured <see cref="OutboxEnvelope" /> through <see cref="IOutboxDispatcher" /> inside
    ///     a fresh DI scope to simulate at-least-once duplicate delivery of the exact stored payload and headers.
    /// </summary>
    /// <param name="envelope">The real captured outbox envelope to redeliver.</param>
    /// <param name="cancellationToken">Token observed while dispatching the envelope.</param>
    /// <returns>Completes when dispatch and scope disposal finish.</returns>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="envelope" /> is <see langword="null" />.
    /// </exception>
    public async ValueTask RedeliverEnvelopeAsync(
        OutboxEnvelope envelope,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(envelope);

        var scope = _services.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            var dispatcher = scope.ServiceProvider.GetRequiredService<IOutboxDispatcher>();
            await dispatcher.DispatchAsync(envelope, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    ///     Requeues a dead-lettered outbox envelope by <paramref name="messageId" /> through
    ///     <see cref="IOutboxManager.RequeueAsync" /> and executes one synchronous delivery pass.
    /// </summary>
    /// <param name="messageId">The dead-lettered <see cref="OutboxEnvelope.Id" /> to requeue.</param>
    /// <param name="allowDeadLetters">Whether dead-lettered outcomes are allowed.</param>
    /// <param name="cancellationToken">Token observed while requeuing and delivering.</param>
    /// <returns>The processor pass result after requeuing.</returns>
    /// <exception cref="AssertionException">
    ///     Thrown when the envelope cannot be requeued or when <paramref name="allowDeadLetters" /> is
    ///     <see langword="false" /> and a dead-lettered envelope occurs during delivery.
    /// </exception>
    [AssertionMethod]
    public async ValueTask<ProcessorPassResult> RequeueDeadLetterAsync(
        Guid messageId,
        bool allowDeadLetters = false,
        CancellationToken cancellationToken = default)
    {
        var scope = _services.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            var manager = scope.ServiceProvider.GetRequiredService<IOutboxManager>();
            var requeued = await manager.RequeueAsync([messageId], cancellationToken).ConfigureAwait(false);
            Expect.That(requeued.Requeued).IsEqualTo(1, $"Expected dead-lettered outbox envelope '{messageId}' to be requeued.");
        }

        return await DeliverOneHopAsync(allowDeadLetters, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    ///     Advances the virtual clock repeatedly and executes synchronous outbox passes until failed messages
    ///     exhaust their configured retry policy or <paramref name="maxSteps" /> steps complete.
    /// </summary>
    /// <param name="stepAdvance">Virtual duration added before each retry pass.</param>
    /// <param name="maxSteps">Maximum advance-and-process iterations.</param>
    /// <param name="cancellationToken">Token observed between and during retry passes.</param>
    /// <returns>The resulting dead-lettered envelopes.</returns>
    /// <exception cref="InvalidOperationException">
    ///     Thrown when no <see cref="SimulatedClock" /> was supplied to the driver.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     Thrown when <paramref name="maxSteps" /> is less than or equal to zero.
    /// </exception>
    public async ValueTask<IReadOnlyList<OutboxEnvelope>> AdvanceAndExhaustRetriesAsync(
        TimeSpan stepAdvance,
        int maxSteps = 20,
        CancellationToken cancellationToken = default)
    {
        if (_clock is null)
        {
            throw new InvalidOperationException(
                "AdvanceAndExhaustRetriesAsync requires a SimulatedClock registered on LiteBusVerificationHost.");
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxSteps);

        for (var step = 0; step < maxSteps; step++)
        {
            var pass = await DeliverOneHopAsync(allowDeadLetters: true, cancellationToken).ConfigureAwait(false);
            var counts = await GetCountsAsync(cancellationToken).ConfigureAwait(false);
            if (!counts.HasUnsettledWork && pass.LeasedCount == 0)
            {
                break;
            }

            _clock.Advance(stepAdvance);
        }

        return await ReadEnvelopesAsync(OutboxStatus.DeadLettered, cancellationToken: cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>
    ///     Asserts that zero envelopes have been moved to <see cref="OutboxStatus.DeadLettered" />, reporting
    ///     the contract name, attempt count, and last error for any dead-lettered row found.
    /// </summary>
    /// <param name="cancellationToken">Token observed while querying dead-lettered envelopes.</param>
    /// <returns>Completes when zero dead-lettered envelopes exist.</returns>
    /// <exception cref="AssertionException">
    ///     Thrown when one or more envelopes are in <see cref="OutboxStatus.DeadLettered" />.
    /// </exception>
    [AssertionMethod]
    public async ValueTask AssertNoDeadLettersAsync(CancellationToken cancellationToken = default)
    {
        var deadLetters = await ReadEnvelopesAsync(OutboxStatus.DeadLettered, cancellationToken: cancellationToken)
            .ConfigureAwait(false);

        if (deadLetters.Count == 0)
        {
            return;
        }

        var detail = string.Join(
            "; ",
            deadLetters.Select(letter =>
                $"{letter.ContractName} ({letter.Id}) after {letter.AttemptCount} attempt(s): {letter.LastError}"));

        Expect.Fail($"Unexpected dead-lettered outbox message(s): {detail}");
    }

    /// <summary>
    ///     Reads a status count safely, defaulting missing keys to zero.
    /// </summary>
    /// <param name="counts">Status map.</param>
    /// <param name="status">Target status.</param>
    /// <returns>The row count.</returns>
    private static int Count(IReadOnlyDictionary<OutboxStatus, int> counts, OutboxStatus status)
    {
        return counts.TryGetValue(status, out var count) ? count : 0;
    }
}
