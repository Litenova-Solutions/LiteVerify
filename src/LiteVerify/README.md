# LiteVerify

`LiteVerify` is the reflection-free verification runner for `.NET 11`. It executes tests with bounded parallelism, generates property inputs with PCG64 (a deterministic pseudo-random number generator), shrinks failing `StateMachine<TState>` traces with `ddmin` (delta debugging minimization), controls virtual time and cooperative scheduling, manages fixture lifecycles, and writes structured JSON reports. Install this package in test hosts or applications that configure and run verification directly through `LiteVerifyBuilder` and `VerificationRunner`; it targets `.NET 11` (`net11.0`) and supports NativeAOT.

## Installation

Install the package from NuGet:

```bash
dotnet add package LiteVerify
```

## Quick Start

Register a generated manifest and any shared services on `LiteVerifyBuilder`, then call `Build()` to create the runner:

```csharp
using LiteVerify;
using LiteVerify.Simulation;

var builder = new LiteVerifyBuilder()
    .AddManifest(myGeneratedManifest)
    .RegisterService(() => new DeterministicClock(DateTimeOffset.UnixEpoch));

var runner = builder.Build();
```

Use `StateMachine<TState>` inside a `[Simulation]` method to run randomized command sequences and shrink failing traces with `ddmin`:

```csharp
using LiteVerify.Abstractions.Assertions;
using LiteVerify.Abstractions.Attributes;
using LiteVerify.Abstractions.Determinism;
using LiteVerify.Simulation;

public sealed class CounterSimulation
{
    [Simulation(MaxSteps = 100)]
    public Task Counter_NeverNegative(SimulationContext context)
    {
        var machine = new StateMachine<int>(
            createInitialState: () => 0,
            actions: [/* StateAction<int> definitions */],
            invariants: [/* StateInvariant<int> checks */]);

        return machine.RunAsync(context).AsTask();
    }
}
```

## Key APIs

- Hosting and runner: `LiteVerifyBuilder`, `VerificationRunner`, `RunOptions`, `VerificationReportWriter`.
- Deterministic simulation and stateful model testing: `DeterministicClock`, `StateMachine<TState>`, `StateAction<TState>`, `StateInvariant<TState>`.
- Diagnostics and streams: `ScopedActivityCapture`, `ScopedMetricCapture`, `FaultInjectingDuplexStream`, `StreamFaultOptions`.
- Process scoping: `EnvScope`.
- Shared contracts (from `LiteVerify.Abstractions`): `IDeterministicScheduler`, `FaultProfile`, `ITraceSink`, and `IRandomGenerator`.

## Compatibility

- Target framework: `.NET 11` (`net11.0`).
- NativeAOT: Yes (`IsAotCompatible` and `EnableTrimAnalyzer` enabled).

## Documentation

- [LiteVerify Repository](https://github.com/Litenova-Solutions/LiteVerify)
- [How LiteVerify Works](https://github.com/Litenova-Solutions/LiteVerify/blob/main/docs/internals.md)
- [Determinism and Simulation](https://github.com/Litenova-Solutions/LiteVerify/blob/main/docs/determinism.md)
- [CLI and Reporting](https://github.com/Litenova-Solutions/LiteVerify/blob/main/docs/cli-and-reporting.md)

MIT License. Created and maintained by [LiteNova Solutions](https://www.litenova.solutions).
