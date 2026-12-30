# LiteVerify Documentation

LiteVerify is a zero-reflection, NativeAOT verification framework, deterministic simulation runner, and SMT theorem prover for .NET 11, maintained by [LiteNova Solutions](https://www.litenova.solutions) under the [MIT License](../LICENSE). Use this index to find the guide or reference for your task.

## Start Here

- [Core Concepts](concepts.md): Plain-language definitions of `[Test]`, `[Property]`, `[Simulation]`, `[Theorem]`, shrinking, virtual clocks, seeds, template database isolation, and a glossary of terms.
- [Coming From xUnit, NUnit, and MSTest](from-legacy-testing.md): API translation table from xUnit, NUnit, MSTest, FluentAssertions, Moq, and Respawn, five changes in how tests are structured, and a four-stage adoption path.
- [Getting Started](getting-started.md): Step-by-step project setup starting with `[Test]` and `[Case]` (no Z3 or Docker required), then adding `[Property]`, `[Simulation]`, and optional `[Theorem]` proofs.
- [Writing and Organizing Tests](writing-and-organizing-tests.md): Rules for picking verification primitives by defect class, laying out stateless suites, choosing fixture isolation modes, and writing shrink-friendly properties and simulations.
- [Vision and Design Philosophy](vision.md): Design goals explaining why LiteVerify separates deterministic protocol verification from boundary fidelity and checks determinism and assertion integrity at compile time.
- [How LiteVerify Works](internals.md): Implementation walkthrough covering Roslyn manifest generation, parallel shrinking, PostgreSQL 18 and SQLite isolation, `libz3` P/Invoke, and `Microsoft.Testing.Platform`.
- [Architecture and Canonical Vocabulary](architecture.md): Seventeen-package dependency graph, package roles, canonical types, and extensibility seams.

## Core Capabilities

- [Determinism and Simulation](determinism.md): Usage guide for `Seed`, `SimulatedClock`, `DeterministicClock`, `DeterministicScheduler`, `FaultProfile`, `StateMachine<TState>` shrinking, and `Verify.RaceAsync`.
- [Database and Container Isolation](database-isolation.md): Configuration for session-shared PostgreSQL 18, SQL Server 2022, MySQL 8.4, SQLite, RabbitMQ 4, Kafka/Redpanda, and custom Testcontainers fixtures.
- [Formal Verification](formal-verification.md): Steps to install `libz3` and write NativeAOT SMT mathematical proofs with `LiteVerify.Theorems.Z3`.
- [LiteBus Verification Harness](litebus.md): Guide to running LiteBus 8.3 commands, queries, events, outbox delivery, recurring jobs, and fault injection synchronously with `LiteVerify.Harnesses.LiteBus` and `LiteVerify.Extensions.Microsoft.DependencyInjection`.

## Reference

- [Compile-Time Analyzers](analyzers.md): Diagnostic reference for `LV1001` through `LV1007`.
- [CLI and Reporting](cli-and-reporting.md): Command-line options, `Microsoft.Testing.Platform` extensibility, TRX output, and the `--report-json` schema.
