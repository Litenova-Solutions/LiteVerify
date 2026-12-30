# Getting Started

LiteVerify runs compiled verification suites on `Microsoft.Testing.Platform` with zero runtime reflection. This guide walks through creating a `.NET 11` verification project starting with `[Test]` and `[Case]` checks (no Docker or `libz3` required), then optionally adding `[Property]`, `[Simulation]`, and `[Theorem]`.

If property-based testing, deterministic simulation, or SMT proofs are new to you, read [Core Concepts](concepts.md) first. If you are migrating from xUnit, NUnit, MSTest, or Moq, read [Coming From xUnit, NUnit, and MSTest](from-legacy-testing.md).

## Prerequisites

- `.NET 11` SDK (`11.0.101` or later).
- Optional, for `[Theorem]` proofs only: native `libz3` installed on your system (see [Formal Verification](formal-verification.md#installing-libz3)).
- Optional, for NativeAOT compilation on Linux: `clang` and `zlib1g-dev`.

## Create the Verification Project

1. Create a console executable project targeting `net11.0`:

```bash
dotnet new console -n Ledger.Verification -f net11.0
cd Ledger.Verification
```

2. Add a `global.json` at the repository root so `dotnet test` uses `Microsoft.Testing.Platform`:

```json
{
  "sdk": {
    "version": "11.0.101",
    "rollForward": "latestPatch",
    "allowPrerelease": false
  },
  "test": {
    "runner": "Microsoft.Testing.Platform"
  }
}
```

3. Install the four core LiteVerify packages:

```bash
dotnet add package LiteVerify.Abstractions
dotnet add package LiteVerify
dotnet add package LiteVerify.SourceGen
dotnet add package LiteVerify.TestingPlatform
```

`LiteVerify.TestingPlatform` ships transitive MSBuild properties that enable `IsTestProject` and `TestingPlatformDotnetTestSupport` automatically. `LiteVerify.SourceGen` generates the zero-reflection `AddGeneratedManifest()` registration method during compilation.

4. Replace `Program.cs` with the LiteVerify entry point:

```csharp
using LiteVerify.Generated;
using LiteVerify.TestingPlatform;

return await LiteVerifyApplication.RunAsync(args, builder =>
{
    builder.AddGeneratedManifest();
});
```

## Write Your First Example Tests

Start with `[Test]` and `[Case]` methods (the equivalent of xUnit's `[Fact]` and `[Theory]` + `[InlineData]`). Create `PricingVerification.cs`:

```csharp
using LiteVerify.Abstractions.Assertions;
using LiteVerify.Abstractions.Attributes;

namespace Ledger.Verification;

[Tag("pricing")]
public sealed class PricingVerification
{
    [Test]
    [Case(1000, 2100, 210)]
    [Case(101, 2100, 21)]
    [Case(0, 2100, 0)]
    public void HalfUpVatRounding_MatchesExpectedCents(
        long netCents,
        long vatRateBps,
        long expectedVatCents)
    {
        var vatCents = ((netCents * vatRateBps) + 5000) / 10000;
        Expect.That(vatCents).IsEqualTo(expectedVatCents);
    }
}
```

Run the suite with `dotnet test`, pass CLI flags directly with `dotnet run`, or publish a NativeAOT binary:

```bash
dotnet test -c Release
dotnet run -c Release -- --tag pricing --slowest 5 --report-json report.json
dotnet publish -c Release -p:PublishAot=true
```

This project builds with compile-time discovery and `LV1001`-`LV1007` analyzer checks enabled, and supports `PublishAot=true`.

## Add Property and Simulation Checks

When a rule must hold across many inputs or across virtual time and faults, add `[Property]` and `[Simulation]` methods to the same project with no extra packages:

```csharp
using LiteVerify.Abstractions.Assertions;
using LiteVerify.Abstractions.Attributes;
using LiteVerify.Abstractions.Determinism;

namespace Ledger.Verification;

[Tag("pricing")]
public sealed class PricingBehaviorVerification
{
    [Property(Cases = 250)]
    public void RefundSplit_NeverExceedsCapturedAmount(PropertyContext property)
    {
        var captured = property.Random.NextInt64(1, 100_000 * property.Size);
        var partA = property.Random.NextInt64(0, captured + 1);
        var partB = property.Random.NextInt64(0, captured - partA + 1);

        Expect.All(all =>
        {
            all.That(partA + partB).IsAtMost(captured);
            all.That(captured - partA - partB).IsAtLeast(0L);
        });
    }

    [Simulation(Runs = 100, MaxSteps = 200)]
    public async ValueTask DeduplicatedDelivery_PreservesLedgerTotal(
        SimulationContext sim,
        CancellationToken cancellationToken)
    {
        var processed = new HashSet<int>();
        var totalApplied = 0L;
        var expectedTotal = 0L;

        for (var step = 0; step < sim.MaxSteps; step++)
        {
            var id = step + 1;
            var amount = sim.Random.NextInt64(100, 5_000);
            expectedTotal += amount;

            var delay = TimeSpan.FromMinutes(sim.Random.NextInt(1, 60));
            sim.Scheduler.ScheduleAfter($"deliver:{id}", delay, _ =>
            {
                if (processed.Add(id))
                {
                    totalApplied += amount;
                }

                return ValueTask.CompletedTask;
            });

            if (sim.Random.NextBool(sim.Faults.DuplicateDeliveryRate))
            {
                sim.Scheduler.ScheduleAfter($"dup:{id}", delay + TimeSpan.FromMinutes(1), _ =>
                {
                    if (processed.Add(id))
                    {
                        totalApplied += amount;
                    }

                    return ValueTask.CompletedTask;
                });
            }
        }

        await sim.Scheduler.RunUntilIdleAsync(sim.MaxSteps * 4, cancellationToken);
        Expect.That(totalApplied).IsEqualTo(expectedTotal);
    }
}
```

When a `[Property]` or `[Simulation]` fails, LiteVerify shrinks the failing case and prints a 64-bit hexadecimal seed. Pass `--seed 0x...` to replay that exact failure deterministically.

## Optional: Add Formal Proofs With Z3

When you need a mathematical proof across an entire integer domain instead of sampled inputs, install `libz3` (see [Formal Verification](formal-verification.md#installing-libz3)) and add `LiteVerify.Theorems.Z3`:

```bash
dotnet add package LiteVerify.Theorems.Z3
```

Register `.UseZ3()` in `Program.cs`:

```csharp
using LiteVerify.Generated;
using LiteVerify.TestingPlatform;
using LiteVerify.Theorems.Z3;

return await LiteVerifyApplication.RunAsync(args, builder =>
{
    builder
        .AddGeneratedManifest()
        .UseZ3();
});
```

Add a `[Theorem]` method accepting `SmtSolver`:

```csharp
using LiteVerify.Abstractions.Attributes;
using LiteVerify.Theorems.Z3.Solving;

namespace Ledger.Verification;

[Tag("pricing")]
public sealed class PricingTheorems
{
    [Theorem]
    public void CreditNoteVat_NeverExceedsInvoiceVat(SmtSolver solver)
    {
        var invoiceNet = solver.Variable("invoice_net_cents");
        var creditNet = solver.Variable("credit_net_cents");
        var vatRateBps = solver.Variable("vat_rate_bps");

        solver.Assume(invoiceNet > 0 & invoiceNet <= 10_000_000_000L);
        solver.Assume(creditNet > 0 & creditNet <= invoiceNet);
        solver.Assume(vatRateBps >= 0 & vatRateBps <= 3000);

        var invoiceVat = ((invoiceNet * vatRateBps) + 5000) / 10000;
        var creditVat = ((creditNet * vatRateBps) + 5000) / 10000;

        solver.Prove(creditVat >= 0 & creditVat <= invoiceVat);
    }
}
```

## Next Steps

- Read [Core Concepts](concepts.md) for definitions and a glossary of LiteVerify terms.
- Read [Coming From xUnit, NUnit, and MSTest](from-legacy-testing.md) for legacy-to-LiteVerify mappings and before-and-after examples.
- Read [Determinism and Simulation](determinism.md) to model stateful systems with `StateMachine<TState>`.
- Read [Database and Container Isolation](database-isolation.md) to add pre-baked PostgreSQL 18, SQL Server, MySQL, SQLite, RabbitMQ, or Kafka fixtures.
- Read [CLI and Reporting](cli-and-reporting.md) for filtering, replay, TRX, and JSON options.
