# Determinism and Simulation

Deterministic Simulation Testing (DST) runs time-dependent, retry-heavy, or stateful code in one process with explicit deterministic inputs instead of wall-clock time, thread-pool timers, and unseeded randomness. You advance virtual hours without calling `Task.Delay`, inject faults per seed, and replay any failure bit-for-bit from one 64-bit `Seed`. If these concepts are new to you, read [Core Concepts](concepts.md#deterministic-simulation-testing-with-simulation) and [Coming From xUnit, NUnit, and MSTest](from-legacy-testing.md#virtual-time-instead-of-wall-clock-sleeps).

LiteVerify runs DST without IL binary rewriting or wall-clock waits. Every `[Property]` and `[Simulation]` derives all randomness, scheduling order, and fault injection from one 64-bit `Seed`.

## Core Primitives

### Seed and Replay (`Seed`)

Every `[Property]` and `[Simulation]` run starts from a 64-bit `Seed` feeding a zero-allocation PCG64 generator (`IRandomGenerator`). Each run index derives an independent child seed via `Seed.Derive(ulong)`. When a run fails, LiteVerify prints the hexadecimal seed (for example `0x4A91F2C018B3E705`); passing `--seed 0x4A91F2C018B3E705` replays that exact execution bit-for-bit.

### Virtual Clock (`SimulatedClock` and `DeterministicClock`)

`SimulatedClock` inherits `System.TimeProvider`, and `DeterministicClock` is its concrete thread-safe implementation in `LiteVerify`. Calling `Advance(TimeSpan)` or `AdvanceTo(DateTimeOffset)` advances virtual time without waiting on the wall clock and fires registered `ITimer` callbacks synchronously in virtual timestamp order. Any production component that accepts `TimeProvider` runs deterministically without `Task.Delay`.

### Cooperative Scheduler (`IDeterministicScheduler`)

`SimulationContext.Scheduler` exposes a deterministic priority queue ordered by `(VirtualInstant, TieBreak)`. Schedule delayed callbacks with `ScheduleAfter(label, delay, action)` and advance work explicitly with `StepNextAsync`, `RunDueAsync`, or `RunUntilIdleAsync(maxSteps, cancellationToken)`. When `FaultProfile.ReorderRate` is positive, the scheduler deterministically jitters due timestamps and tie-breaks using the run's seeded PRNG.

### Fault Profiles (`FaultProfile`)

LiteVerify samples a distinct `FaultProfile` per simulation seed covering `DuplicateDeliveryRate`, `MessageDropRate`, `TransientFailureRate`, `ReorderRate`, and `LeaseExpiryRate`. Instead of running every seed at one average fault probability, different seeds exercise clean runs, heavy-duplicate regimes, transient-error storms, and out-of-order deliveries.

## Action-Space State Machines (`StateMachine<TState>`)

Use `StateMachine<TState>` inside a `[Simulation]` method to test stateful systems with multiple transitions and invariants that must hold after every step.

```csharp
var machine = new StateMachine<AccountState>(
    createInitialState: static () => new AccountState(balance: 0),
    actions:
    [
        new StateAction<AccountState>("deposit", (state, sim, _) =>
        {
            state.Deposit(sim.Random.NextInt64(1, 500));
            return ValueTask.CompletedTask;
        }),
        new StateAction<AccountState>("withdraw", (state, sim, _) =>
        {
            state.TryWithdraw(sim.Random.NextInt64(1, 500));
            return ValueTask.CompletedTask;
        }),
    ],
    invariants:
    [
        new StateInvariant<AccountState>("non-negative-balance", (state, _) =>
        {
            Expect.That(state.Balance).IsAtLeast(0L);
        }),
    ]);

await machine.RunAsync(sim, cancellationToken);
```

When an action or invariant fails, `StateMachine<TState>` truncates the run to the failing prefix and runs delta-debugging (`ddmin`) replay minimization (up to 128 candidate evaluations against fresh initial states). It throws `SimulationFalsifiedException` with the replay seed and minimal failing step sequence.

## Synchronized Concurrency Races (`Verify.RaceAsync`)

Use `Verify.RaceAsync` for multi-connection or thread-level races, such as database optimistic-concurrency updates or unique-constraint checks:

```csharp
var outcomes = await Verify.RaceAsync(
    participants: 4,
    (index, ct) => TryReserveSlotAsync(connectionString, slotId, ct),
    cancellationToken);

Expect.That(outcomes.Count(ok => ok)).IsEqualTo(1);
```

`Verify.RaceAsync` holds every participant on a shared `TaskCompletionSource` barrier and releases all participants simultaneously once every task reaches the gate.

## Compile-Time Determinism Guard (`LV1001`)

`LiteVerify.SourceGen` enforces determinism inside every `[Simulation]` method (including lambdas, local functions, and `using static` imports) at compile time via diagnostic `LV1001`. It rejects `DateTime.Now`, `DateTime.UtcNow`, `DateTime.Today`, `DateTimeOffset.Now`, `DateTimeOffset.UtcNow`, `DateTimeOffset.Today`, `Task.Delay`, `Thread.Sleep`, `Random.Shared`, `new Random(...)`, `RandomNumberGenerator.*`, `Stopwatch.GetTimestamp`, `Stopwatch.StartNew`, `Environment.TickCount`, `Environment.TickCount64`, `TimeProvider.System`, `Guid.NewGuid`, and `Guid.CreateVersion7`. See [Compile-Time Analyzers](analyzers.md#lv1001).
