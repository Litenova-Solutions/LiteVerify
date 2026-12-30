# LiteVerify.Extensions.Microsoft.DependencyInjection

`LiteVerify.Extensions.Microsoft.DependencyInjection` adds `IServiceCollection` extension methods that replace `TimeProvider` with a LiteVerify `SimulatedClock`. Install this package when application services resolved from Microsoft dependency injection need deterministic virtual time during verification without framework-specific harnesses. The package targets `.NET 11` (`net11.0`) and supports NativeAOT.

## Installation

Install the package from NuGet:

```bash
dotnet add package LiteVerify.Extensions.Microsoft.DependencyInjection
```

## Quick Start

Register a deterministic clock on your `ServiceCollection`, resolve `SimulatedClock`, and advance virtual time inside a test:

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

To reuse an existing `SimulationContext.Clock` instance instead of creating a new clock, call `UseLiteVerifyClock`:

```csharp
services.UseLiteVerifyClock(context.Clock);
```

## Key APIs

- `LiteVerifyServiceCollectionExtensions.UseLiteVerifyClock(this IServiceCollection, SimulatedClock)`: Removes existing `TimeProvider` and `SimulatedClock` registrations and registers the supplied clock as a singleton for both types.
- `LiteVerifyServiceCollectionExtensions.AddLiteVerifyClock(this IServiceCollection, DateTimeOffset? startUtc = null)`: Creates a `DeterministicClock` (defaulting to `2026-01-01T00:00:00Z`) and registers it as both `TimeProvider` and `SimulatedClock`.

## Compatibility

- Target framework: `.NET 11` (`net11.0`).
- NativeAOT: Yes (`IsAotCompatible` and `EnableTrimAnalyzer` enabled).

## Documentation

- [LiteVerify Repository](https://github.com/Litenova-Solutions/LiteVerify)
- [Determinism and Simulation](https://github.com/Litenova-Solutions/LiteVerify/blob/main/docs/determinism.md)
- [LiteBus Verification Harness](https://github.com/Litenova-Solutions/LiteVerify/blob/main/docs/litebus.md)

MIT License. Created and maintained by [LiteNova Solutions](https://www.litenova.solutions).
