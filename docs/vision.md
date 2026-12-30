# Vision and Design Philosophy

LiteVerify is a zero-reflection, NativeAOT verification framework, deterministic simulation runner, and SMT theorem prover for .NET 11, built on `Microsoft.Testing.Platform` by [LiteNova Solutions](https://www.litenova.solutions).

## Problems LiteVerify Addresses

Software verification suites commonly break down in two places:

1. **Slow and flaky feedback loops:** Per-assembly containers, live background polling loops racing against teardown, `Task.Delay` waits, and multi-step HTTP setup chains push feedback loops from seconds to minutes or hours.
2. **Low-signal assertions:** Example-only mocked unit tests often mirror implementation blind spots, while coarse end-to-end suites rarely expose concurrency interleavings, rounding edge cases, or illegal state-machine transitions.

LiteVerify addresses both directly through compile-time Roslyn discovery, single-process deterministic simulation under virtual time, pre-baked real-database fixture isolation, compile-time assertion guards, and optional native `Z3` theorem proving.

## Four Verification Primitives

1. **`[Test]` (with optional `[Case(...)]`):** Deterministic scenario and tabular checks with caller-argument `Expect.That(...)` assertions and reusable `[UseFixture<TFixture>]` leases.
2. **`[Property]`:** Universal generated invariants powered by a zero-allocation PCG64 generator and counterexample shrinking.
3. **`[Simulation]`:** Single-process Deterministic Simulation Testing (DST) with `SimulatedClock : TimeProvider`, cooperative discrete-event scheduling, per-seed `FaultProfile` injection, `StateMachine<TState>` shrinking, and exact `--seed` replay.
4. **`[Theorem]`:** Mathematical SMT verification over symbolic terms via NativeAOT `[LibraryImport("libz3")]` bindings (`UNSAT` proves all constrained inputs; `SAT` extracts concrete counterexample values).

## Guiding Principles

1. **Speed is a correctness feature:** Compile-time manifests eliminate reflection scanning, simulations compress virtual days into milliseconds, and real databases isolate through pre-baked templates and pooled savepoints rather than per-suite containers.
2. **Zero reflection and NativeAOT support:** Discovery, invocation, caller-argument assertions, JSON reporting, and `libz3` bindings compile ahead of time without runtime reflection or IL rewriting. The core runtime, TestingPlatform, DI, SQLite, Workspace, Snapshots, and Z3 packages are NativeAOT-verified; container, relational Docker database, broker, Roslyn, and LiteBus adapter packages target JIT hosts.
3. **Determinism by construction:** Wall-clock reads (`DateTime.UtcNow`, `DateTimeOffset.Today`, `TimeProvider.System`, `Environment.TickCount64`), stopwatch reads (`Stopwatch.GetTimestamp`, `Stopwatch.StartNew`), sleeps (`Task.Delay`, `Thread.Sleep`), unseeded randomness (`Random.Shared`, `new Random(...)`, `RandomNumberGenerator.*`), and random GUIDs (`Guid.NewGuid`, `Guid.CreateVersion7`) inside `[Simulation]` bodies, lambdas, or local functions are compile-time errors (`LV1001`).
4. **Separate protocol semantics from boundary fidelity:** Verify business rules, concurrency interleavings, retries, leases, and time jumps in-process via `[Simulation]` and `[Property]`; verify SQL constraints, locks, migrations, and wire serialization against the real engine via pre-baked `[UseFixture<TFixture>]` templates.
5. **Prove invariants mathematically where universal correctness matters:** Combine focused `[Test]` examples with `[Property]` sweeps and `Z3` `[Theorem]` proofs for financial arithmetic, rounding, conservation laws, and policy rules.
6. **Guard against hollow tests and broken wiring at compile time:** Analyzers `LV1002`-`LV1007` reject empty tests, proof assemblies that reference no production code, tautological expectations, return types outside the strict non-async `void`, `Task`, or `ValueTask` allowlist (including `async void`, `Task<T>`, and `ValueTask<T>`), undiscoverable `file`-local, inaccessible, or open-generic verification methods/types, and unmatched `FixtureLease<TState>` parameters.
7. **Consumer-agnostic modularity:** `LiteVerify.Abstractions` carries zero NuGet dependencies, every optional package states its role in its package name, and no consumer domain terminology enters LiteVerify APIs or CLI flags.

## Non-Goals

- No VSTest adapter layer (`Microsoft.Testing.Platform` only).
- No runtime reflection assembly scanning or IL binary rewriting.
- No dependencies on third-party test, assertion, or mocking frameworks (`xUnit`, `NUnit`, `MSTest`, `FluentAssertions`, `AwesomeAssertions`, `Moq`, `NSubstitute`, or `Respawn`).
- No coupling core packages (`LiteVerify.Abstractions`, `LiteVerify`, `LiteVerify.SourceGen`, `LiteVerify.TestingPlatform`) to PostgreSQL, SQLite, `LiteBus`, ASP.NET Core, or `Z3`.
- No substituting SQLite for PostgreSQL when verifying PostgreSQL applications.
