# Compile-Time Analyzers

`LiteVerify.SourceGen` ships four Roslyn analyzers (`LV1001` through `LV1004`) enabled as compile-time errors by default. They enforce deterministic simulations and prevent empty or tautological verification methods from passing silently.

## Diagnostic Summary

| ID | Category | Default Severity | Purpose |
| :--- | :--- | :--- | :--- |
| `LV1001` | `LiteVerify.Determinism` | Error | Rejects non-deterministic clock, sleep, RNG, and GUID APIs inside `[Simulation]` methods. |
| `LV1002` | `LiteVerify.Integrity` | Error | Rejects verification methods that perform no assertion, state-machine run, outbox check, or theorem proof. |
| `LV1003` | `LiteVerify.Integrity` | Error | Rejects proof assemblies that opt into `LiteVerifyRequireProductionReference` without referencing a production assembly. |
| `LV1004` | `LiteVerify.Integrity` | Error | Rejects compile-time tautological `Expect.That(...)` assertions that can never fail. |

## LV1001

**Title:** Non-deterministic API used inside `[Simulation]`

Triggered when a method decorated with `[Simulation]` directly accesses any of the following non-deterministic members:

- `DateTime.Now`, `DateTime.UtcNow`, `DateTime.Today`
- `DateTimeOffset.Now`, `DateTimeOffset.UtcNow`
- `Task.Delay`, `Thread.Sleep`
- `Random.Shared`
- `Guid.NewGuid`, `Guid.CreateVersion7`

**How to fix:** Replace wall-clock reads, sleeps, and unseeded randomness with `SimulationContext.Clock`, `SimulationContext.Scheduler`, and `SimulationContext.Random`.

## LV1002

**Title:** Verification method contains no expectation

Triggered when a method decorated with `[Test]`, `[Case]`, `[Property]`, `[Simulation]`, or `[Theorem]` completes without calling a terminal assertion or proof primitive. Calling `Expect.That(value)` alone without a terminal check (such as `.IsEqualTo(...)`) still triggers `LV1002`.

Recognized proof primitives:

- Any terminal method on `Expect`, `Expectation<TValue>`, or `AssertionGroup`
- `SmtSolver.Prove` or `SmtSolver.Check` (`LiteVerify.Theorems.Z3`)
- `StateMachine<TState>.RunAsync` (`LiteVerify`)
- `OutboxDriver.AssertNoDeadLettersAsync`, `RequeueDeadLetterAsync`, `DeliverOneHopAsync`, or `DrainToSettledAsync` (`LiteVerify.Harnesses.LiteBus`)

**How to fix:** Add an explicit `Expect.That(...)` assertion, `StateMachine<TState>.RunAsync(...)` call, `OutboxDriver` check, or `SmtSolver.Prove(...)` / `Check(...)` call.

## LV1003

**Title:** Proof assembly references no production assembly

Opt-in compilation-end diagnostic for projects that set `<LiteVerifyRequireProductionReference>true</LiteVerifyRequireProductionReference>` in their `.csproj` file. `LiteVerify.SourceGen` exposes this MSBuild property automatically via `buildTransitive/LiteVerify.SourceGen.props`.

Triggered when the verification project references only `System*`, `Microsoft.*`, `LiteVerify*`, `netstandard`, or `mscorlib` assemblies and no production project or package assembly.

**How to fix:** Add a `<ProjectReference>` or `<PackageReference>` to the production library under verification so proofs exercise real production code rather than duplicated local formulas.

## LV1004

**Title:** Verification method contains a tautological expectation

Triggered when an `Expect.That(...)` check can never fail regardless of production behavior:

- `Expect.That(true).IsTrue()` or constant literal expressions evaluating to `true`
- `Expect.That(false).IsFalse()` or constant literal expressions evaluating to `false`
- `Expect.That(1).IsEqualTo(1)` (identical pure literal constants on both sides for `IsEqualTo`, `IsAtLeast`, or `IsAtMost`)
- `Expect.That(value).IsEqualTo(value)` (comparing an identifier or deterministic member/element expression against itself for `IsEqualTo`, `IsAtLeast`, or `IsAtMost`)

**How to fix:** Assert against an independent expected value, oracle, or domain invariant produced by the code under test.
