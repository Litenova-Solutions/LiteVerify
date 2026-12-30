# Getting Started

LiteVerify runs compiled verification suites on `Microsoft.Testing.Platform` with zero runtime reflection. The core runtime, TestingPlatform, DI, SQLite, Workspace, Snapshots, and Z3 packages are NativeAOT-verified; container, relational Docker database, broker, Roslyn, and LiteBus adapter packages target JIT hosts. This guide walks through creating a .NET 11 verification project that exercises `[Test]`, `[Case]`, `[Property]`, `[Simulation]`, and `[Theorem]`.

## Prerequisites

- `.NET 11` SDK (`11.0.101` or later).
- Optional for `[Theorem]` proofs: native `libz3` installed on your system (see [Formal Verification](formal-verification.md#installing-libz3)).
- Optional for NativeAOT compilation on Linux: `clang` and `zlib1g-dev`.

## Create the Verification Project

1. Create a console executable project targeting `net11.0` and configure `global.json` so `dotnet test` uses `Microsoft.Testing.Platform`.

```bash
dotnet new console -n Ledger.Verification -f net11.0
cd Ledger.Verification
```

2. Add a `global.json` in your repository root selecting `Microsoft.Testing.Platform`:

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

3. Install the core LiteVerify packages (and optional `LiteVerify.Theorems.Z3` if you want SMT proofs):

```bash
dotnet add package LiteVerify.Abstractions
dotnet add package LiteVerify
dotnet add package LiteVerify.SourceGen
dotnet add package LiteVerify.TestingPlatform
dotnet add package LiteVerify.Theorems.Z3
```

`LiteVerify.TestingPlatform` ships transitive MSBuild properties that enable `IsTestProject` and `TestingPlatformDotnetTestSupport` automatically, and `LiteVerify.SourceGen` generates the zero-reflection `AddGeneratedManifest()` registration method at compile time.

## Configure Program.cs

Replace `Program.cs` with the LiteVerify `Microsoft.Testing.Platform` entry point:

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

## Write Your First Verification Suite

Add `PricingVerification.cs` with one example of each verification primitive:

```csharp
using LiteVerify.Abstractions.Assertions;
using LiteVerify.Abstractions.Attributes;
using LiteVerify.Abstractions.Determinism;
using LiteVerify.Theorems.Z3.Solving;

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

## Run and Publish

Run the suite through `dotnet test`, direct execution, or NativeAOT (when using only the NativeAOT-verified core, TestingPlatform, DI, SQLite, Workspace, Snapshots, and Z3 packages):

```bash
dotnet test -c Release
dotnet run -c Release -- --tag pricing --slowest 5 --report-json report.json
dotnet publish -c Release -p:PublishAot=true
```

When a `[Property]` or `[Simulation]` fails, the output prints a 64-bit hexadecimal seed. Pass `--seed 0x...` to replay that exact failure deterministically.

## Next Steps

- Read [Determinism and Simulation](determinism.md) to model stateful systems with `StateMachine<TState>`.
- Read [Database Isolation](database-isolation.md) to add pre-baked PostgreSQL 18 or SQLite fixtures.
- Read [CLI and Reporting](cli-and-reporting.md) for all filtering, replay, TRX, and JSON options.
