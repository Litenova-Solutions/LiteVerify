# LiteVerify.Harnesses.LiteBus

Deterministic in-process verification harness for LiteBus 8.3. Provides scope-safe command, query, and event mediation, synchronous outbox draining and dead-letter control, virtual-clock recurring job stepping, and reflection-free fault-injecting outbox dispatch.

## Installation

```bash
dotnet add package LiteVerify.Harnesses.LiteBus
```

## Quick Start

```csharp
using LiteVerify.Abstractions.Determinism;
using LiteVerify.Harnesses.LiteBus;
using LiteVerify.Harnesses.LiteBus.Harness;
using Microsoft.Extensions.DependencyInjection;

var services = new ServiceCollection();
// Register LiteBus handlers and your IOutboxDispatcher implementation here.
services.UseLiteVerifyOutboxFaults<MyOutboxDispatcher>(random, faultProfile);

await using var provider = services.BuildServiceProvider();
await using var host = new LiteBusVerificationHost(provider, clock);

await host.SendAsync(new MyCommand());
await host.Outbox.DrainToSettledAsync();
await host.Recurring.RunDueOnceAsync();
```

## Key APIs

- `LiteBusVerificationHost`: Scope-safe `IAsyncDisposable` host exposing `SendAsync`, `QueryAsync`, `PublishAsync`, `Outbox`, `Recurring`, `Services`, and `Clock`.
- `OutboxDriver`: Synchronous deterministic driver for stepping outbox hops, draining to settled state, requeuing dead letters, and asserting zero dead letters.
- `RecurringJobDriver`: Virtual-clock driver for executing due recurring commands without background polling loops.
- `FaultInjectingOutboxDispatcher`: Reflection-free `IOutboxDispatcher` decorator injecting deterministic transient failures and duplicate deliveries from a `FaultProfile`.
- `LiteVerifyLiteBusServiceExtensions.UseLiteVerifyOutboxFaults`: Registers `FaultInjectingOutboxDispatcher` around a concrete `IOutboxDispatcher` implementation.
- `OutboxCounts` and `OutboxDrainSummary`: Structured outbox state and drain reports.

## Compatibility

- Target framework: `.NET 11` (`net11.0`).
- Runtime: JIT (designed for LiteBus 8.3).

## Documentation

- [LiteVerify Repository](https://github.com/Litenova-Solutions/LiteVerify)
- [LiteBus Verification Harness](https://github.com/Litenova-Solutions/LiteVerify/blob/main/docs/litebus.md)
- [Determinism and Simulation](https://github.com/Litenova-Solutions/LiteVerify/blob/main/docs/determinism.md)

MIT License. Created and maintained by [LiteNova Solutions](https://www.litenova.solutions).
