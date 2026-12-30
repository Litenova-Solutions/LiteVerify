# LiteVerify.Abstractions

`LiteVerify.Abstractions` contains the contracts, attributes, caller-argument assertions, determinism primitives, and fixture abstractions for LiteVerify. Install this package in verification libraries and custom fixture packages when you want to avoid pulling in runtime runners or third-party test frameworks. The package targets `.NET 11` (`net11.0`), supports NativeAOT (ahead-of-time compilation), and has zero NuGet dependencies or project references.

## Installation

Install the package from NuGet:

```bash
dotnet add package LiteVerify.Abstractions
```

## Quick Start

The following class defines a parameterized `[Test]` case and a `[Property]` check using only types from `LiteVerify.Abstractions`:

```csharp
using LiteVerify.Abstractions.Assertions;
using LiteVerify.Abstractions.Attributes;
using LiteVerify.Abstractions.Determinism;

[Tag("pricing")]
public sealed class PricingVerification
{
    [Test]
    [Case(1000, 2100, 210)]
    [Case(101, 2100, 21)]
    public void HalfUpVatRounding_MatchesExpectedCents(long netCents, long vatRateBps, long expectedVatCents)
    {
        var vatCents = ((netCents * vatRateBps) + 5000) / 10000;
        Expect.That(vatCents).IsEqualTo(expectedVatCents);
    }

    [Property(Cases = 200)]
    public void Split_NeverExceedsTotal(PropertyContext property)
    {
        var total = property.Random.NextInt64(1, 100_000 * property.Size);
        var part = property.Random.NextInt64(0, total + 1);
        Expect.That(part).IsAtMost(total);
    }
}
```

## Key APIs

- Assertions: `Expect`, `Expectation<TValue>`, `AssertionGroup`, `AssertionException`, `[AssertionMethod]`.
- Test attributes: `[Test]`, `[Case]`, `[CaseSource]`, `[Property]`, `[Simulation]`, `[Theorem]`, `[Tag]`, `[Exclusive]`, `[UseFixture<TFixture>]`, `[ContractSuite<TContract>]`.
- Determinism: `Seed`, `IRandomGenerator`, `SimulatedClock`, `IDeterministicScheduler`, `FaultProfile`, `PropertyContext`, `SimulationContext`.
- Fixtures and discovery: `ITestFixture<TState>`, `FixtureLease<TState>`, `IsolationMode`, `IVerificationManifest`, `TestDescriptor`, `TestId`, `TestKind`.
- Execution and concurrency: `Verify`, `Skip`, `TestExecutionContext`, `ITraceSink`, `TestOutcome`.

## Compatibility

- Target framework: `.NET 11` (`net11.0`).
- NativeAOT: Yes (`IsAotCompatible` and `EnableTrimAnalyzer` enabled).
- Dependencies: Zero NuGet dependencies and zero project references.

## Documentation

- [LiteVerify Repository](https://github.com/Litenova-Solutions/LiteVerify)
- [Getting Started](https://github.com/Litenova-Solutions/LiteVerify/blob/main/docs/getting-started.md)
- [Writing and Organizing Tests](https://github.com/Litenova-Solutions/LiteVerify/blob/main/docs/writing-and-organizing-tests.md)
- [Architecture and Canonical Vocabulary](https://github.com/Litenova-Solutions/LiteVerify/blob/main/docs/architecture.md)

MIT License. Created and maintained by [LiteNova Solutions](https://www.litenova.solutions).
