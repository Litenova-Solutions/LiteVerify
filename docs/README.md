# LiteVerify Documentation

LiteVerify is a zero-reflection, NativeAOT verification framework, deterministic simulation runner, and SMT theorem prover for .NET 11, maintained by [LiteNova Solutions](https://www.litenova.solutions) under the [MIT License](../LICENSE). Use this index to find the guide or reference for your task.

## Start Here

- [Getting Started](getting-started.md): Install LiteVerify packages, write your first `[Test]`, `[Property]`, `[Simulation]`, and `[Theorem]` suite, and run it under JIT or NativeAOT.
- [Writing and Organizing Tests](writing-and-organizing-tests.md): Choose verification primitives by defect class, structure stateless suites beyond legacy AAA, pick fixture isolation modes, and write shrink-friendly properties and simulations.
- [How LiteVerify Works](internals.md): Understand LiteVerify's internals from Roslyn manifest generation and parallel shrinking to PostgreSQL 18 / SQLite isolation, `libz3` P/Invoke, and `Microsoft.Testing.Platform`.
- [Vision and Design Philosophy](vision.md): Understand why LiteVerify separates deterministic protocol verification from boundary fidelity and enforces determinism and assertion integrity at compile time.
- [Architecture and Canonical Vocabulary](architecture.md): Review the nine-package dependency graph, package roles, canonical types, and extensibility seams.

## Core Capabilities

- [Determinism and Simulation](determinism.md): Work with `Seed`, `SimulatedClock`, `DeterministicClock`, `DeterministicScheduler`, `FaultProfile`, `StateMachine<TState>` shrinking, and `Verify.RaceAsync`.
- [Database Isolation](database-isolation.md): Configure pre-baked PostgreSQL 18 (`LiteVerify.Fixtures.PostgreSql`) and SQLite (`LiteVerify.Fixtures.Sqlite`) templates, savepoints, and clones.
- [Formal Verification](formal-verification.md): Install `libz3` and write NativeAOT SMT mathematical proofs with `LiteVerify.Theorems.Z3`.
- [LiteBus Verification Harness](litebus.md): Drive LiteBus 8.3 commands, queries, events, outbox delivery, recurring jobs, and fault injection synchronously with `LiteVerify.Harnesses.LiteBus` and `LiteVerify.Extensions.Microsoft.DependencyInjection`.

## Reference

- [Compile-Time Analyzers](analyzers.md): Diagnostic reference for `LV1001`, `LV1002`, `LV1003`, and `LV1004`.
- [CLI and Reporting](cli-and-reporting.md): Command-line options, `Microsoft.Testing.Platform` integration, TRX output, and the `--report-json` schema.
