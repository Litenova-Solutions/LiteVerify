# LiteVerify.Extensions.Microsoft.DependencyInjection

`IServiceCollection` extensions that replace `TimeProvider` with a LiteVerify `SimulatedClock` so application services resolved from Microsoft DI observe deterministic virtual time during verification without pulling in framework-specific harnesses.

## Installation

```bash
dotnet add package LiteVerify.Extensions.Microsoft.DependencyInjection
```

## Quick Start

```csharp
using LiteVerify.Abstractions.Determinism;
using LiteVerify.Extensions.Microsoft.DependencyInjection;
using Microsoft.Extensions.DependencyInjection;

var services = new ServiceCollection();
services.AddLiteVerifyClock(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));

using var provider = services.BuildServiceProvider();
var clock = provider.GetRequiredService<SimulatedClock>();
clock.Advance(TimeSpan.FromMinutes(5));
```

Or bind an existing `SimulationContext.Clock`:

```csharp
services.UseLiteVerifyClock(context.Clock);
```

## Key APIs

- `LiteVerifyServiceCollectionExtensions.UseLiteVerifyClock(this IServiceCollection, SimulatedClock)`: Removes existing `TimeProvider` and `SimulatedClock` registrations and adds the supplied clock as a singleton for both types.
- `LiteVerifyServiceCollectionExtensions.AddLiteVerifyClock(this IServiceCollection, DateTimeOffset? startUtc = null)`: Creates a `DeterministicClock` (defaulting to `2026-01-01T00:00:00Z`) and registers it as both `TimeProvider` and `SimulatedClock`.

## Compatibility

- Target framework: `.NET 11` (`net11.0`).
- NativeAOT: Yes (`IsAotCompatible` and `EnableTrimAnalyzer` enabled).

## Documentation

- [LiteVerify Repository](https://github.com/Litenova-Solutions/LiteVerify)
- [Determinism and Simulation](https://github.com/Litenova-Solutions/LiteVerify/blob/main/docs/determinism.md)
- [LiteBus Verification Harness](https://github.com/Litenova-Solutions/LiteVerify/blob/main/docs/litebus.md)

MIT License. Created and maintained by [LiteNova Solutions](https://www.litenova.solutions).
