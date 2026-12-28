# Third-Party Notices

LiteVerify is licensed under the [MIT License](LICENSE). Published LiteVerify packages depend on or interoperate with the third-party open-source components listed below. Each component remains subject to its own license terms.

## Direct NuGet Dependencies of Published Packages

| Package | Used By | License | Source |
| :--- | :--- | :--- | :--- |
| `Microsoft.CodeAnalysis.CSharp` | `LiteVerify.SourceGen` (build/analyzer host) | MIT | [dotnet/roslyn](https://github.com/dotnet/roslyn) |
| `Microsoft.Testing.Platform` | `LiteVerify.TestingPlatform` | MIT | [microsoft/testfx](https://github.com/microsoft/testfx) |
| `Microsoft.Testing.Extensions.TrxReport` | `LiteVerify.TestingPlatform` | MIT | [microsoft/testfx](https://github.com/microsoft/testfx) |
| `Npgsql` | `LiteVerify.Fixtures.PostgreSql` | PostgreSQL License | [npgsql/npgsql](https://github.com/npgsql/npgsql) |
| `Testcontainers.PostgreSql` | `LiteVerify.Fixtures.PostgreSql` | MIT | [testcontainers/testcontainers-dotnet](https://github.com/testcontainers/testcontainers-dotnet) |
| `Microsoft.Data.Sqlite` | `LiteVerify.Fixtures.Sqlite` | MIT | [dotnet/efcore](https://github.com/dotnet/efcore) |
| `LiteBus.*` (`Commands`, `Events`, `Queries`, `Messaging`, `Outbox`, `Recurring`) | `LiteVerify.Harnesses.LiteBus` | MIT | [litenova/LiteBus](https://github.com/litenova/LiteBus) |

## Notable Transitive NuGet Dependencies

| Package | Used By | License | Source |
| :--- | :--- | :--- | :--- |
| `SQLitePCLRaw.*` | `LiteVerify.Fixtures.Sqlite` (via `Microsoft.Data.Sqlite`) | Apache-2.0 | [ericsink/SQLitePCL.raw](https://github.com/ericsink/SQLitePCL.raw) |
| `SQLite` | `LiteVerify.Fixtures.Sqlite` (via `Microsoft.Data.Sqlite`) | Public Domain | [sqlite.org](https://sqlite.org/copyright.html) |

## Optional Runtime Native Libraries

| Library | Used By | License | Source |
| :--- | :--- | :--- | :--- |
| `Z3 Theorem Prover` (`libz3`) | `LiteVerify.Theorems.Z3` (dynamically loaded at runtime; not redistributed in the NuGet package) | MIT | [Z3Prover/z3](https://github.com/Z3Prover/z3) |

## Build-Time Development Dependencies

| Package | Used By | License | Source |
| :--- | :--- | :--- | :--- |
| `StyleCop.Analyzers` | Build-time static analysis (`PrivateAssets=all`, not shipped in runtime dependencies) | MIT | [DotNetAnalyzers/StyleCopAnalyzers](https://github.com/DotNetAnalyzers/StyleCopAnalyzers) |
