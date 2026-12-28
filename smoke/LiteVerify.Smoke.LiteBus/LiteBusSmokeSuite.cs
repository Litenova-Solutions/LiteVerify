using LiteBus.Commands;
using LiteBus.Commands.Abstractions;
using LiteBus.Commands.Recurring;
using LiteBus.Events;
using LiteBus.Events.Abstractions;
using LiteBus.Extensions.Microsoft.DependencyInjection;
using LiteBus.Messaging;
using LiteBus.Outbox;
using LiteBus.Outbox.Abstractions;
using LiteBus.Outbox.Dispatch.InProcess;
using LiteBus.Outbox.Storage.InMemory;
using LiteBus.Queries;
using LiteBus.Queries.Abstractions;
using LiteVerify.Abstractions.Assertions;
using LiteVerify.Abstractions.Attributes;
using LiteVerify.Abstractions.Determinism;
using LiteVerify.Extensions.Microsoft.DependencyInjection;
using LiteVerify.Harnesses.LiteBus;
using LiteVerify.Harnesses.LiteBus.Harness;
using LiteVerify.Harnesses.LiteBus.Simulation;
using Microsoft.Extensions.DependencyInjection;

namespace LiteVerify.Smoke.LiteBus;

[Tag("litebus")]
public sealed class LiteBusSmokeSuite
{
    [Test]
    public async ValueTask CommandStagesOutboxEnvelope_AndOneHopDeliveryUpdatesProjection(
        CancellationToken cancellationToken)
    {
        var store = new InMemoryLedgerStore();
        await using var host = CreateHost(store, clock: null, random: null, faults: null);

        var entryId = Guid.NewGuid();
        var recorded = await host.SendAsync<RecordEntryCommand, long>(
            new RecordEntryCommand(entryId, 2500),
            cancellationToken: cancellationToken);

        Expect.That(recorded).IsEqualTo(2500L);

        // Before outbox drain: envelope is staged pending and projection has not yet received it.
        var staged = await host.Outbox.ReadEnvelopesAsync(OutboxStatus.Pending, "ledger.entry-recorded", cancellationToken: cancellationToken);
        Expect.That(staged.Count).IsEqualTo(1);
        var projectedBefore = await host.QueryAsync<ReadProjectedTotalQuery, long>(new ReadProjectedTotalQuery(), cancellationToken: cancellationToken);
        Expect.That(projectedBefore).IsEqualTo(0L);

        // One deterministic synchronous hop delivers the envelope with zero background threads or sleeps.
        var pass = await host.Outbox.DeliverOneHopAsync(cancellationToken: cancellationToken);
        Expect.That(pass.SucceededCount).IsEqualTo(1);

        var projectedAfter = await host.QueryAsync<ReadProjectedTotalQuery, long>(new ReadProjectedTotalQuery(), cancellationToken: cancellationToken);
        Expect.That(projectedAfter).IsEqualTo(2500L);
    }

    [Test]
    public async ValueTask RealCapturedEnvelopeRedelivery_ProvesHandlerIdempotency(
        CancellationToken cancellationToken)
    {
        var store = new InMemoryLedgerStore();
        await using var host = CreateHost(store, clock: null, random: null, faults: null);

        await host.SendAsync<RecordEntryCommand, long>(new RecordEntryCommand(Guid.NewGuid(), 4000), cancellationToken: cancellationToken);

        var staged = await host.Outbox.ReadEnvelopesAsync(OutboxStatus.Pending, "ledger.entry-recorded", cancellationToken: cancellationToken);
        Expect.That(staged.Count).IsEqualTo(1);
        var envelopeId = staged[0].Id;

        await host.Outbox.DeliverOneHopAsync(cancellationToken: cancellationToken);
        await host.Outbox.RedeliverAsync(envelopeId, cancellationToken: cancellationToken);

        var projected = await host.QueryAsync<ReadProjectedTotalQuery, long>(new ReadProjectedTotalQuery(), cancellationToken: cancellationToken);
        Expect.That(projected).IsEqualTo(4000L);
        Expect.That(store.ObservedDeliveries).IsEqualTo(2);
    }

    [Simulation(Runs = 1, MaxSteps = 10)]
    [Tag("recurring")]
    public async ValueTask VirtualClockAdvance_DrivesRecurringCommandsWithoutBackgroundLoopsOrSleeps(
        SimulationContext sim,
        CancellationToken cancellationToken)
    {
        var store = new InMemoryLedgerStore();
        await using var host = CreateHost(store, sim.Clock, sim.Random, FaultProfile.None);

        // First due pass runs immediately once; second pass at same instant does not re-run.
        await host.Recurring.RunDueOnceAsync(drainOutbox: true, cancellationToken);
        await host.Recurring.RunDueOnceAsync(drainOutbox: true, cancellationToken);
        Expect.That(store.SweepCount).IsEqualTo(1);

        // Jump virtual time forward by 1 hour instantaneously (0 ms sleep) -> runs once more.
        await host.Recurring.AdvanceAndRunDueAsync(TimeSpan.FromHours(1), drainOutbox: true, cancellationToken);
        Expect.That(store.SweepCount).IsEqualTo(2);

        // Jump forward by 30 minutes -> not yet due.
        await host.Recurring.AdvanceAndRunDueAsync(TimeSpan.FromMinutes(30), drainOutbox: true, cancellationToken);
        Expect.That(store.SweepCount).IsEqualTo(2);

        // Jump another 30 minutes -> due again!
        await host.Recurring.AdvanceAndRunDueAsync(TimeSpan.FromMinutes(30), drainOutbox: true, cancellationToken);
        Expect.That(store.SweepCount).IsEqualTo(3);
    }

    [Simulation(Runs = 64, MaxSteps = 40)]
    [Tag("simulation")]
    public async ValueTask OutboxFaultInjectionSimulation_PreservesExactProjectionUnderDuplicatesAndTransientFaults(
        SimulationContext sim,
        CancellationToken cancellationToken)
    {
        var store = new InMemoryLedgerStore();
        await using var host = CreateHost(store, sim.Clock, sim.Random, sim.Faults, sim.Trace);

        var expectedTotal = 0L;
        for (var step = 0; step < sim.MaxSteps; step++)
        {
            var action = sim.Random.NextInt(0, 3);
            if (action == 0)
            {
                var amount = sim.Random.NextInt64(10, 5000);
                expectedTotal += amount;
                var id = new Guid(
                    (uint)step,
                    (ushort)(sim.RunIndex & 0xFFFF),
                    0x4000,
                    (byte)(sim.Seed.Value & 0xFF),
                    (byte)((sim.Seed.Value >> 8) & 0xFF),
                    (byte)((sim.Seed.Value >> 16) & 0xFF),
                    (byte)((sim.Seed.Value >> 24) & 0xFF),
                    (byte)((sim.Seed.Value >> 32) & 0xFF),
                    (byte)((sim.Seed.Value >> 40) & 0xFF),
                    (byte)((sim.Seed.Value >> 48) & 0xFF),
                    (byte)((sim.Seed.Value >> 56) & 0xFF));

                await host.SendAsync<RecordEntryCommand, long>(
                    new RecordEntryCommand(id, amount),
                    cancellationToken: cancellationToken);
            }
            else if (action == 1)
            {
                await host.Outbox.DeliverOneHopAsync(allowDeadLetters: true, cancellationToken);
            }
            else
            {
                sim.Clock.Advance(TimeSpan.FromMinutes(5));
                await host.Outbox.DeliverOneHopAsync(allowDeadLetters: true, cancellationToken);
            }
        }

        // Advance clock and drain until every retryable transient fault has retried and settled cleanly.
        for (var i = 0; i < 20; i++)
        {
            var counts = await host.Outbox.GetCountsAsync(cancellationToken);
            if (!counts.HasUnsettledWork)
            {
                break;
            }

            sim.Clock.Advance(TimeSpan.FromMinutes(10));
            await host.Outbox.DrainToSettledAsync(allowDeadLetters: true, cancellationToken: cancellationToken);
        }

        // Requeue any envelope that exhausted retries under an extreme transient fault seed and finish cleanly.
        var deadLetters = await host.Outbox.ReadEnvelopesAsync(OutboxStatus.DeadLettered, cancellationToken: cancellationToken);
        foreach (var letter in deadLetters)
        {
            for (var retry = 0; retry < 15; retry++)
            {
                var pass = await host.Outbox.RequeueDeadLetterAsync(letter.Id, allowDeadLetters: true, cancellationToken);
                if (pass.SucceededCount > 0)
                {
                    break;
                }

                sim.Clock.Advance(TimeSpan.FromMinutes(10));
            }
        }

        var actualTotal = await host.QueryAsync<ReadProjectedTotalQuery, long>(new ReadProjectedTotalQuery(), cancellationToken: cancellationToken);
        Expect.That(actualTotal).IsEqualTo(expectedTotal);
    }

    private static LiteBusVerificationHost CreateHost(
        InMemoryLedgerStore store,
        SimulatedClock? clock,
        IRandomGenerator? random,
        FaultProfile? faults,
        LiteVerify.Abstractions.Outcomes.ITraceSink? trace = null)
    {
        var services = new ServiceCollection();
        services.AddSingleton(store);
        if (clock is not null)
        {
            services.UseLiteVerifyClock(clock);
        }

        services.AddLiteBus(liteBus =>
        {
            liteBus.AddMessaging(_ => { });

            liteBus.AddCommands(commands =>
            {
                commands.Register<RecordEntryCommandHandler>();
                commands.Register<HourlySweepCommandHandler>();
                commands.AddRecurring(() => new HourlySweepCommand(), options => options.Interval = TimeSpan.FromHours(1));
            });

            liteBus.AddQueries(queries => queries.Register<ReadProjectedTotalQueryHandler>());
            liteBus.AddEvents(events => events.Register<EntryRecordedProjectionHandler>());

            liteBus.AddOutbox(outbox =>
            {
                outbox.Contracts.Register<EntryRecordedEvent>("ledger.entry-recorded");
                outbox.UseInMemoryStorage();
                outbox.UseInProcessDispatch();
            });
        });

        if (random is not null && faults is not null)
        {
            services.UseLiteVerifyOutboxFaults<EventOutboxDispatcher>(random, faults, trace);
        }

        var provider = services.BuildServiceProvider();
        return new LiteBusVerificationHost(provider, clock, ownsProvider: true);
    }

    public sealed record RecordEntryCommand(Guid EntryId, long AmountCents) : ICommand<long>;

    public sealed record HourlySweepCommand : ICommand;

    public sealed record ReadProjectedTotalQuery : IQuery<long>;

    public sealed record EntryRecordedEvent(Guid EntryId, long AmountCents) : IEvent;

    public sealed class InMemoryLedgerStore
    {
        private readonly HashSet<Guid> _projectedIds = [];
        private long _projectedTotal;
        private int _observedDeliveries;
        private int _sweepCount;

        public long ProjectedTotal => Volatile.Read(ref _projectedTotal);

        public int ObservedDeliveries => Volatile.Read(ref _observedDeliveries);

        public int SweepCount => Volatile.Read(ref _sweepCount);

        public void ApplyProjection(Guid entryId, long amountCents)
        {
            Interlocked.Increment(ref _observedDeliveries);
            lock (_projectedIds)
            {
                if (_projectedIds.Add(entryId))
                {
                    _projectedTotal += amountCents;
                }
            }
        }

        public void RecordSweep()
        {
            Interlocked.Increment(ref _sweepCount);
        }
    }

    public sealed class RecordEntryCommandHandler : ICommandHandler<RecordEntryCommand, long>
    {
        private readonly IOutbox _outbox;

        public RecordEntryCommandHandler(IOutbox outbox)
        {
            _outbox = outbox;
        }

        public async Task<long> HandleAsync(RecordEntryCommand message, CancellationToken cancellationToken = default)
        {
            await _outbox.EnqueueAsync(
                OutboxEnqueueItem<EntryRecordedEvent>.From(new EntryRecordedEvent(message.EntryId, message.AmountCents)),
                cancellationToken);
            return message.AmountCents;
        }
    }

    public sealed class HourlySweepCommandHandler : ICommandHandler<HourlySweepCommand>
    {
        private readonly InMemoryLedgerStore _store;

        public HourlySweepCommandHandler(InMemoryLedgerStore store)
        {
            _store = store;
        }

        public Task HandleAsync(HourlySweepCommand message, CancellationToken cancellationToken = default)
        {
            _store.RecordSweep();
            return Task.CompletedTask;
        }
    }

    public sealed class ReadProjectedTotalQueryHandler : IQueryHandler<ReadProjectedTotalQuery, long>
    {
        private readonly InMemoryLedgerStore _store;

        public ReadProjectedTotalQueryHandler(InMemoryLedgerStore store)
        {
            _store = store;
        }

        public Task<long> HandleAsync(ReadProjectedTotalQuery message, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(_store.ProjectedTotal);
        }
    }

    public sealed class EntryRecordedProjectionHandler : IEventHandler<EntryRecordedEvent>
    {
        private readonly InMemoryLedgerStore _store;

        public EntryRecordedProjectionHandler(InMemoryLedgerStore store)
        {
            _store = store;
        }

        public Task HandleAsync(EntryRecordedEvent message, CancellationToken cancellationToken = default)
        {
            _store.ApplyProjection(message.EntryId, message.AmountCents);
            return Task.CompletedTask;
        }
    }
}
