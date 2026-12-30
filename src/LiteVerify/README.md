# LiteVerify

Zero-reflection, NativeAOT verification runner for .NET 11 providing bounded parallel execution, PCG64 property generation, `StateMachine<TState>` shrinking with `ddmin`, deterministic virtual time and cooperative scheduling, fixture lifecycle management, and structured JSON reporting.

## Installation

```bash
dotnet add package LiteVerify
```

## Quick Start

```csharp
using LiteVerify;
using LiteVerify.Simulation;

var builder = new LiteVerifyBuilder()
    .AddManifest(myGeneratedManifest)
    .RegisterService(() => new DeterministicClock(DateTimeOffset.UnixEpoch));

var runner = builder.Build();
```

Use `StateMachine<TState>` inside a `[Simulation]` method to drive randomized command sequences and automatically shrink failing traces with `ddmin`:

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
