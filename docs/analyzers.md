# Compile-Time Analyzers

`LiteVerify.SourceGen` ships seven Roslyn analyzers (`LV1001` through `LV1007`), all enabled by default. Six report compile-time errors to enforce deterministic simulations, assertion integrity, valid return types, and fixture bindings; `LV1006` reports a warning for verification declarations that cannot be discovered.

## Diagnostic Summary

| ID | Category | Default Severity | Purpose |
| :--- | :--- | :--- | :--- |
| `LV1001` | `LiteVerify.Determinism` | Error | Rejects non-deterministic clock, sleep, RNG, and GUID APIs inside `[Simulation]` methods. |
| `LV1002` | `LiteVerify.Integrity` | Error | Rejects verification methods that perform no assertion, `[AssertionMethod]` helper call, state-machine run, outbox check, or theorem proof. |
| `LV1003` | `LiteVerify.Integrity` | Error | Rejects proof assemblies that opt into `LiteVerifyRequireProductionReference` without referencing a production assembly. |
| `LV1004` | `LiteVerify.Integrity` | Error | Rejects compile-time tautological `Expect.That(...)` assertions that can never fail. |
| `LV1005` | `LiteVerify.Integrity` | Error | Enforces a strict allowlist of non-async `void`, `Task`, or `ValueTask` return types on verification methods. |
| `LV1006` | `LiteVerify.Discovery` | Warning | Warns on inaccessible, `file`-local, or open-generic verification methods and types that cannot be discovered. |
| `LV1007` | `LiteVerify.Discovery` | Error | Rejects `FixtureLease<TState>` parameters with no matching `[UseFixture<TFixture>]` attribute providing `TState`. |

## LV1001

**Title:** Non-deterministic API used inside `[Simulation]`

This diagnostic fires when a method decorated with `[Simulation]` accesses any of these non-deterministic APIs (including inside lambdas, local functions, and `using static` imports):

- `DateTime.Now`, `DateTime.UtcNow`, `DateTime.Today`
- `DateTimeOffset.Now`, `DateTimeOffset.UtcNow`, `DateTimeOffset.Today`
- `Task.Delay`, `Thread.Sleep`
- `Random.Shared`, `new Random(...)`
- `RandomNumberGenerator.*`
- `Stopwatch.GetTimestamp`, `Stopwatch.StartNew`
- `Environment.TickCount`, `Environment.TickCount64`
- `TimeProvider.System`
- `Guid.NewGuid`, `Guid.CreateVersion7`

**How to fix:** Replace wall-clock reads, sleeps, and unseeded randomness with `SimulationContext.Clock`, `SimulationContext.Scheduler`, and `SimulationContext.Random`.

## LV1002

**Title:** Verification method contains no expectation

This diagnostic fires when a method decorated with `[Test]`, `[Case]`, `[Property]`, `[Simulation]`, or `[Theorem]` completes without calling a terminal assertion or proof primitive. Calling `Expect.That(value)` alone without a terminal check (such as `.IsEqualTo(...)`) still triggers `LV1002`.

The analyzer recognizes these proof primitives:

- Any terminal method on `Expect`, `Expectation<TValue>`, or `AssertionGroup` (excluding `Expect.That`, `Expect.Sequence`, and `Expect.CollectAsync`)
- Any method decorated with `[AssertionMethod]` (`LiteVerify.Abstractions.Assertions`), including the stepping and assertion methods on `OutboxDriver` (`LiteVerify.Harnesses.LiteBus`)
- `SmtSolver.Prove` or `SmtSolver.Check` (`LiteVerify.Theorems.Z3`)
- `StateMachine<TState>.RunAsync` (`LiteVerify`)

`LV1002` ignores uninvoked lambdas and local functions so only assertions that execute in the verification method body satisfy the rule.

**How to fix:** Add an explicit `Expect.That(...)` terminal assertion, `[AssertionMethod]` helper call, `StateMachine<TState>.RunAsync(...)` call, or `SmtSolver.Prove(...)` / `Check(...)` call. Annotate custom assertion helpers with `[AssertionMethod]` so `LV1002` recognizes them without hardcoding library-specific method names.

## LV1003

**Title:** Proof assembly references no production assembly

`LV1003` is an opt-in compilation-end diagnostic for projects that set `<LiteVerifyRequireProductionReference>true</LiteVerifyRequireProductionReference>` in their `.csproj` file. `LiteVerify.SourceGen` exposes this MSBuild property automatically via `buildTransitive/LiteVerify.SourceGen.props`.

It fires when the verification project references only `System*`, `Microsoft.*`, `LiteVerify*`, `netstandard`, or `mscorlib` assemblies and no production project or package assembly.

**How to fix:** Add a `<ProjectReference>` or `<PackageReference>` to the production library under verification so proofs exercise production code rather than duplicated local formulas.

## LV1004

**Title:** Verification method contains a tautological expectation

This diagnostic fires when an `Expect.That(...)` check can never fail regardless of production behavior:

- `Expect.That(true).IsTrue()` or constant literal expressions evaluating to `true`
- `Expect.That(false).IsFalse()` or constant literal expressions evaluating to `false`
- `Expect.That(1).IsEqualTo(1)` (identical pure literal constants on both sides for `IsEqualTo`, `IsAtLeast`, or `IsAtMost`)
- `Expect.That(value).IsEqualTo(value)` (comparing an identifier or deterministic member/element expression against itself for `IsEqualTo`, `IsAtLeast`, or `IsAtMost`)

**How to fix:** Assert against an independent expected value, oracle, or domain invariant produced by the code under test.

## LV1005

**Title:** Verification method has unsupported return type

This diagnostic fires when a method decorated with `[Test]`, `[Case]`, `[Property]`, `[Simulation]`, or `[Theorem]` uses any return type outside the strict allowlist of non-async `void`, `Task`, or `ValueTask`. It rejects `async void` and all other return types (including `Task<T>`, `ValueTask<T>`, `int`, and custom awaitables).

**How to fix:** Change the method return type to non-async `void`, `Task`, or `ValueTask`.

## LV1006

**Title:** Verification method cannot be discovered

Default severity is Warning. This diagnostic fires when a verification attribute is applied to a non-public method, a generic method, or a method inside an open-generic, `file`-local, or inaccessible containing type that `LiteVerify.SourceGen` cannot emit into a zero-reflection manifest. Containing types may be `public`, `internal`, or `protected internal`.

**How to fix:** Make the verification method `public` and non-generic, and place it inside a non-generic `public`, `internal`, or `protected internal` containing type (or bind open-generic contract suites with `[ContractSuite<TContract>]`).

## LV1007

**Title:** FixtureLease parameter has no matching `[UseFixture]`

This diagnostic fires when a concrete verification method requests a `FixtureLease<TState>` parameter and neither the method nor its containing type hierarchy declares a matching `[UseFixture<TFixture>]` providing `TState`.

**How to fix:** Add `[UseFixture<TFixture>]` for a fixture implementing `ITestFixture<TState>` to the verification method, its class, or a base class.
