# LiteVerify.Fixtures.Roslyn

`LiteVerify.Fixtures.Roslyn` is a Roslyn compilation, diagnostic analyzer, and incremental source generator verification fixture for LiteVerify with no xUnit dependency. It compiles source strings into in-memory `CSharpCompilation` instances using cached runtime metadata references and throws `AssertionException` with diagnostic details when expectations fail. Install this package in test projects that verify custom Roslyn analyzers or source generators; it targets `.NET 11` (`net11.0`) and requires the JIT runtime because Roslyn compilation APIs are JIT-only.

## Installation

Install the package from NuGet:

```bash
dotnet add package LiteVerify.Fixtures.Roslyn
```

## Quick Start

Compile C# source in memory, inspect raw analyzer diagnostics, or assert expected diagnostics directly:

```csharp
using LiteVerify.Fixtures.Roslyn.Compilation;
using LiteVerify.Fixtures.Roslyn.Verification;

var compilation = RoslynCompilationFactory.Create("public sealed class Subject { }");
var diagnostics = await RoslynVerifier.GetAnalyzerDiagnosticsAsync(
    compilation,
    [new MyDiagnosticAnalyzer()]);

await RoslynVerifier.VerifyAnalyzerAsync(
    "public sealed class Subject { }",
    new MyDiagnosticAnalyzer(),
    [
        new ExpectedDiagnostic { Id = "MY0001" },
    ]);
```

## Key APIs

- `RoslynCompilationFactory`: Creates in-memory `CSharpCompilation` and `AnalyzerOptions` instances backed by lazily cached `TRUSTED_PLATFORM_ASSEMBLIES` references.
- `RoslynVerifier`: Runs diagnostic analyzers and incremental source generators (`GetAnalyzerDiagnosticsAsync`, `VerifyAnalyzerAsync`, `VerifyGeneratorIncremental`, and generator verification helpers).
- `ExpectedDiagnostic`: Specifies expected diagnostic ID, severity, message, or location assertions.
- `GeneratorRunSummary`: Captures generated source outputs and diagnostics from an incremental generator run.
- `IncrementalGeneratorCachingSummary`: Captures step-level caching comparisons across incremental generator runs.
- `RoslynSourceFile` and `RoslynVerificationOptions`: Multi-file and `.editorconfig` compilation inputs.

## Compatibility

- Target framework: `.NET 11` (`net11.0`).
- Runtime: JIT (`IsAotCompatible` and `EnableTrimAnalyzer` are disabled because Roslyn compilation APIs are JIT-only).

## Documentation

- [LiteVerify Repository](https://github.com/Litenova-Solutions/LiteVerify)
- [Compile-Time Analyzers](https://github.com/Litenova-Solutions/LiteVerify/blob/main/docs/analyzers.md)

MIT License. Created and maintained by [LiteNova Solutions](https://www.litenova.solutions).
