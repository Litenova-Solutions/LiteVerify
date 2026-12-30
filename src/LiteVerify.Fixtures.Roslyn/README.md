# LiteVerify.Fixtures.Roslyn

Zero-xUnit Roslyn compilation, diagnostic analyzer, and incremental source generator verification fixture for LiteVerify. Builds in-memory `CSharpCompilation` instances backed by cached runtime metadata references and raises `AssertionException` with detailed diagnostics when expectations fail.

## Installation

```bash
dotnet add package LiteVerify.Fixtures.Roslyn
```

## Quick Start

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
- `IncrementalGeneratorCachingSummary`: Captures step-level caching comparisons from incremental generator runs.
- `RoslynSourceFile` and `RoslynVerificationOptions`: Multi-file and `.editorconfig` compilation inputs.

## Compatibility

- Target framework: `.NET 11` (`net11.0`).
- Runtime: JIT (`IsAotCompatible` and `EnableTrimAnalyzer` explicitly disabled because Roslyn compilation APIs are JIT-only).

## Documentation

- [LiteVerify Repository](https://github.com/Litenova-Solutions/LiteVerify)
- [Compile-Time Analyzers](https://github.com/Litenova-Solutions/LiteVerify/blob/main/docs/analyzers.md)

MIT License. Created and maintained by [LiteNova Solutions](https://www.litenova.solutions).
