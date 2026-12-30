# LiteVerify.TestingPlatform

`LiteVerify.TestingPlatform` adapts LiteVerify to `Microsoft.Testing.Platform` (MTP) through an `ITestFramework` implementation. Install this package in LiteVerify executable test projects to connect `dotnet test`, IDE Test Explorers, TRX reporting, CLI filtering, deterministic seed replay, and sharding. The package targets `.NET 11` (`net11.0`), supports NativeAOT, and uses `Microsoft.Testing.Platform` without any VSTest dependency.

## Installation

Install the package from NuGet:

```bash
dotnet add package LiteVerify.TestingPlatform
```

## Quick Start

Start the test application from `Program.cs` and register your generated manifest:

```csharp
using LiteVerify.Generated;
using LiteVerify.TestingPlatform;

return await LiteVerifyApplication.RunAsync(args, builder =>
{
    builder.AddGeneratedManifest();
});
```

Run tests with `dotnet test` or invoke the compiled executable directly with LiteVerify flags:

```bash
dotnet test -c Release
dotnet run -c Release -- --tag pricing --seed 42 --slowest 5 --report-json report.json
```

Use the `configurePlatform` overload when you need to register extra `Microsoft.Testing.Platform` extensions such as coverage or hang dumps.

## Key APIs

- `LiteVerifyApplication.RunAsync(string[], Action<LiteVerifyBuilder>)`: Runs the test executable on `Microsoft.Testing.Platform` with native TRX support.
- `LiteVerifyApplication.RunAsync(string[], Action<LiteVerifyBuilder>, Action<ITestApplicationBuilder>?)`: Registers additional MTP extensions after `AddTrxReportProvider()`.
- Supported CLI flags: `--seed`, `--filter`, `--filter-not`, `--tag`, `--exclude-tag`, `--kind`, `--shard`, `--max-concurrency`, `--fail-fast`, `--fail-on-skip`, `--slowest`, `--report-json`, and `--update-snapshots`.

## Compatibility

- Target framework: `.NET 11` (`net11.0`).
- NativeAOT: Yes (`IsAotCompatible` and `EnableTrimAnalyzer` enabled).
- Platform: `Microsoft.Testing.Platform` only (no VSTest dependency). Ships `buildTransitive/LiteVerify.TestingPlatform.props`.

## Documentation

- [LiteVerify Repository](https://github.com/Litenova-Solutions/LiteVerify)
- [CLI and Reporting](https://github.com/Litenova-Solutions/LiteVerify/blob/main/docs/cli-and-reporting.md)
- [Getting Started](https://github.com/Litenova-Solutions/LiteVerify/blob/main/docs/getting-started.md)

MIT License. Created and maintained by [LiteNova Solutions](https://www.litenova.solutions).
