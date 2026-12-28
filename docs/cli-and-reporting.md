# CLI and Reporting

`LiteVerify.TestingPlatform` hosts every verification executable directly on `Microsoft.Testing.Platform` (MTP). You can run suites through `dotnet test`, IDE Test Explorers (Visual Studio, Rider, VS Code), `dotnet run`, or directly as a compiled NativeAOT executable.

## CLI Options

Pass LiteVerify options directly to the executable or after `--` with `dotnet run` or `dotnet test`:

| Option | Value | Description |
| :--- | :--- | :--- |
| `--seed` | Hex (`0x...`) or decimal `ulong` | Overrides random seed generation for deterministic replay of `[Property]` and `[Simulation]` runs. |
| `--filter` | Substring or `*` wildcard | Selects descriptors whose assembly, ID, or display name matches any supplied pattern (repeatable). |
| `--tag` | Tag name | Selects descriptors carrying at least one matching `[Tag("...")]` (repeatable, case-insensitive). |
| `--kind` | `Test`, `Property`, `Simulation`, or `Theorem` | Restricts execution to the specified verification primitive kinds (repeatable, case-insensitive). |
| `--max-concurrency` | Positive integer | Caps concurrent test execution (defaults to `Environment.ProcessorCount`). |
| `--fail-fast` | Flag | Stops scheduling new items after the first failing, falsified, or refuted item. |
| `--slowest` | Positive integer | Prints the slowest `N` executed items sorted by wall-clock duration at session end. |
| `--report-json` | File path (supports `--report-json=<path>`) | Writes an atomic, sorted JSON summary and per-test result report. |

All remaining arguments are forwarded unchanged to `Microsoft.Testing.Platform`, including `--list-tests`, `--report-trx`, `--report-trx-filename`, `--results-directory`, and `--filter-uid`.

## Common Invocations

```bash
# Discover compiled tests with zero reflection
dotnet run -c Release -- --list-tests

# Run only simulations tagged "outbox" with an explicit replay seed
dotnet run -c Release -- --kind Simulation --tag outbox --seed 0x0123456789ABCDEF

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
