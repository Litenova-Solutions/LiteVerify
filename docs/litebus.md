# LiteBus Verification Harness

`LiteVerify.Harnesses.LiteBus` drives real LiteBus 8.3 commands, queries, events, transactional outbox envelopes, and recurring commands deterministically in-process with zero background polling loops and zero `Task.Delay` waits. Pair it with `LiteVerify.Extensions.Microsoft.DependencyInjection` to replace the host's `TimeProvider` with `SimulatedClock`.

## Installation

```bash
dotnet add package LiteVerify.Extensions.Microsoft.DependencyInjection
dotnet add package LiteVerify.Harnesses.LiteBus
```

## Wiring Virtual Time and Fault Injection

Register your application services and LiteBus modules as in production, then swap `TimeProvider` using `UseLiteVerifyClock` (from `LiteVerify.Extensions.Microsoft.DependencyInjection`) and optionally decorate your outbox dispatcher with `UseLiteVerifyOutboxFaults` (from `LiteVerify.Harnesses.LiteBus`):

```csharp
var services = new ServiceCollection();
services.UseLiteVerifyClock(sim.Clock);

services.AddLiteBus(liteBus =>
{
    liteBus.AddMessaging(_ => { });
    liteBus.AddCommands(c => c.RegisterFromAssembly(typeof(MyCommand).Assembly));
    liteBus.AddQueries(q => q.RegisterFromAssembly(typeof(MyQuery).Assembly));
    liteBus.AddEvents(e => e.RegisterFromAssembly(typeof(MyEvent).Assembly));
    liteBus.AddOutbox(outbox =>
    {
        outbox.Contracts.Register<EntryRecorded>("ledger.entry-recorded", 1);
        outbox.UseInMemoryStorage();
        outbox.UseInProcessDispatch();
    });
});

services.UseLiteVerifyOutboxFaults<EventOutboxDispatcher>(sim.Random, sim.Faults, sim.Trace);

await using var host = new LiteBusVerificationHost(services.BuildServiceProvider(), sim.Clock);
```

If you only need a deterministic `TimeProvider` in a non-LiteBus .NET DI container (for example ASP.NET Core or a background worker), install `LiteVerify.Extensions.Microsoft.DependencyInjection` on its own and call `services.UseLiteVerifyClock(clock)` or `services.AddLiteVerifyClock(startUtc)`.

## Mediation, Outbox, and Recurring Drivers

### Scope-Safe Mediation (`LiteBusVerificationHost`)

Every call to `host.SendAsync`, `host.QueryAsync`, and `host.PublishAsync` creates and disposes a fresh `AsyncServiceScope`, matching production per-request DI scoping.

### Synchronous Outbox Control (`OutboxDriver`)

`host.Outbox` exposes explicit, deterministic outbox stepping:

- `GetCountsAsync()`: Reads `Pending`, `Publishing`, `Published`, `Failed`, and `DeadLettered` envelope counts without mutating storage.
- `ReadEnvelopesAsync(status, contractName, tenantId)`: Queries stored `OutboxEnvelope` entries, paginating automatically across all pages beyond 200 rows.
- `DeliverOneHopAsync()`: Executes one synchronous outbox processor pass.
- `DrainToSettledAsync(maxPasses = 50, allowDeadLetters = false, cancellationToken = default)`: Loops synchronous delivery passes without advancing time until no deliverable envelopes remain.
- `AdvanceAndExhaustRetriesAsync(stepAdvance, maxSteps = 20, cancellationToken = default)`: Advances `SimulatedClock` by `stepAdvance` between retry passes until retries settle or `maxSteps` is reached.
- `RedeliverAsync(envelopeId)`: Re-dispatches a real captured envelope to prove consumer idempotency.
- `RequeueDeadLetterAsync(envelopeId)` and `AssertNoDeadLettersAsync()`: Requeues dead-lettered envelopes or fails immediately when unexpected dead letters exist (paginating across all pages beyond 200 rows).

### Virtual-Clock Recurring Commands (`RecurringJobDriver`)

`host.Recurring` drives registered `LiteBus.Commands.Recurring` jobs without live timers:

- `AdvanceAndRunDueAsync(delta, drainOutbox)`: Advances `SimulatedClock` by `delta`, evaluates every due recurring schedule, and optionally drains staged outbox envelopes.
- `RunDueOnceAsync(drainOutbox = true, cancellationToken = default)`: Evaluates schedules due at the current virtual instant without advancing the clock.
