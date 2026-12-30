# CLI and Reporting

`LiteVerify.TestingPlatform` hosts every verification executable directly on `Microsoft.Testing.Platform` (MTP). You can run suites through `dotnet test`, IDE Test Explorers (Visual Studio, Rider, VS Code), `dotnet run`, or directly as a compiled NativeAOT executable.

## CLI Options

Pass LiteVerify options directly to the executable or after `--` with `dotnet run` or `dotnet test`:

| Option | Value | Description |
| :--- | :--- | :--- |
| `--seed` | Hex (`0x...`) or decimal `ulong` | Overrides random seed generation for deterministic replay of `[Property]` and `[Simulation]` runs. |
| `--filter` | Substring or `*` wildcard | Selects descriptors whose assembly, ID, or display name matches any supplied pattern (repeatable). |
| `--filter-not` | Substring or `*` wildcard | Excludes descriptors whose assembly, ID, or display name matches any supplied pattern (repeatable). |
| `--tag` | Tag name | Selects descriptors carrying at least one matching `[Tag("...")]` (repeatable, case-insensitive). |
| `--exclude-tag` | Tag name | Excludes descriptors carrying any matching `[Tag("...")]` (repeatable, case-insensitive). |
| `--kind` | `Test`, `Property`, `Simulation`, or `Theorem` | Restricts execution to the specified verification primitive kinds (repeatable, case-insensitive). |
| `--shard` | `<index>/<total>` (1-based) | Partitions the filtered descriptor set deterministically across CI jobs (`1 <= index <= total`). |
| `--max-concurrency` | Positive integer | Caps concurrent test execution (defaults to `Environment.ProcessorCount`). |
| `--fail-fast` | Flag | Stops scheduling new items after the first failing, falsified, or refuted item. |
| `--fail-on-skip` | Flag | Treats skipped tests (including runtime `Skip.When`/`Skip.Unless`/`Skip.OnPlatform` skips) as failures for strict CI runs. |
| `--slowest` | Positive integer | Prints the slowest `N` executed items sorted by wall-clock duration at session end. |
| `--report-json` | File path (supports `--report-json=<path>`) | Writes an atomic, sorted JSON summary and per-test result report. |
| `--update-snapshots` | Flag | Sets `LITEVERIFY_UPDATE_SNAPSHOTS=1` to update golden snapshot baselines during the run. |

All options are registered with `Microsoft.Testing.Platform` via `ICommandLineOptionsProvider` so they appear in `--help` and participate in MTP argument validation. All remaining arguments are forwarded unchanged to `Microsoft.Testing.Platform`, including `--list-tests`, `--report-trx`, `--report-trx-filename`, `--results-directory`, and `--filter-uid`.

## Extending Microsoft.Testing.Platform (`configurePlatform`)

`LiteVerifyApplication.RunAsync` accepts an optional `configurePlatform` callback (`Action<ITestApplicationBuilder>?`) invoked after `AddTrxReportProvider()`. Use it to register additional `Microsoft.Testing.Platform` extensions such as hang dumps or code coverage without replacing the LiteVerify host:

```csharp
using LiteVerify.Generated;
using LiteVerify.TestingPlatform;

return await LiteVerifyApplication.RunAsync(
    args,
    builder => builder.AddGeneratedManifest(),
    configurePlatform: appBuilder =>
    {
        // Register additional MTP extensions such as HangDump or CodeCoverage here.
    });
```

## Common Invocations

```bash
# Discover compiled tests with zero reflection
dotnet run -c Release -- --list-tests

# Run only simulations tagged "outbox" with an explicit replay seed
dotnet run -c Release -- --kind Simulation --tag outbox --seed 0x0123456789ABCDEF

# Run shard 2 of 4, excluding slow-tagged items, and fail if anything skips
dotnet run -c Release -- --shard 2/4 --exclude-tag slow --fail-on-skip

# Exclude matching names and update golden snapshot baselines
dotnet run -c Release -- --filter-not "*Integration*" --update-snapshots

# Emit both TRX (via MTP) and LiteVerify's NativeAOT JSON report
dotnet run -c Release -- --report-trx --report-json TestResults/liteverify.json --slowest 10

# Run via dotnet test (requires global.json test.runner = Microsoft.Testing.Platform)
dotnet test -c Release -- --tag pricing --fail-fast
```

## JSON Report Schema (`--report-json`)

`VerificationReportWriter` serializes reports using `Utf8JsonWriter` with zero reflection (fully compatible with `PublishAot=true`). Results are sorted deterministically by `id` and written atomically via a temporary sibling file.

```json
{
  "schemaVersion": 1,
  "assembly": "LiteVerify.Smoke, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null",
  "generatedAtUtc": "2026-12-28T18:00:00.0000000+00:00",
  "summary": {
    "total": 11,
    "passed": 11,
    "failed": 0,
    "skipped": 0,
    "falsified": 0,
    "refuted": 0,
    "durationMs": 42.15
  },
  "results": [
    {
      "id": "LiteVerify.Smoke.CoreSmokeSuite.HalfUpVatRounding_MatchesExpectedCents[0]",
      "displayName": "HalfUpVatRounding_MatchesExpectedCents(1000, 2100, 210)",
      "kind": "Test",
      "tags": ["smoke"],
      "assembly": "LiteVerify.Smoke, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null",
      "namespace": "LiteVerify.Smoke",
      "typeName": "CoreSmokeSuite",
      "methodName": "HalfUpVatRounding_MatchesExpectedCents",
      "isolationMode": "Savepoint",
      "fixtureType": null,
      "runs": 1,
      "maxSteps": 0,
      "rootSeed": null,
      "startedAtUtc": "2026-12-28T18:00:00.0000000+00:00",
      "durationMs": 0.42,
      "outcome": "Passed",
      "summary": null,
      "message": null,
      "location": {
        "file": "/path/to/CoreSmokeSuite.cs",
        "line": 19,
        "column": 17
      }
    }
  ]
}
```

When an entry is `Falsified`, the result object includes `rootSeed`, `message`, `shrinkSteps`, and `traceLines`. When an entry is `Refuted`, it includes `message` and `counterexample` variable assignments.
