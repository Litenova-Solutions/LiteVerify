# LiteVerify.SourceGen

Build-time Roslyn incremental source generator and `LV1001`-`LV1007` diagnostic analyzers for LiteVerify. Generates zero-reflection `IVerificationManifest` discovery delegates at compile time and enforces determinism, assertion integrity, valid return types, and fixture bindings before tests run.

## Installation

```bash
dotnet add package LiteVerify.SourceGen
```

## Quick Start

Install `LiteVerify.SourceGen` in every test project, then register the generated manifest in `Program.cs`:

```csharp
using LiteVerify.Generated;
using LiteVerify.TestingPlatform;

return await LiteVerifyApplication.RunAsync(args, builder =>
{
    builder.AddGeneratedManifest();
});
```

Optionally enable `LV1003` in your `.csproj` to ensure the verification assembly references a production assembly:

```xml
<PropertyGroup>
  <LiteVerifyRequireProductionReference>true</LiteVerifyRequireProductionReference>
</PropertyGroup>
```

## Key APIs and Analyzers

- `VerificationManifestGenerator`: Roslyn incremental generator emitting sorted, reflection-free `AddGeneratedManifest()` registration code with stable ECMA-335 test identities.
- `VerificationRulesAnalyzer`: Enforces seven diagnostics:
  - `LV1001` (Error): Non-deterministic clock, sleep, RNG, or GUID API used inside `[Simulation]`.
  - `LV1002` (Error): Verification method contains no expectation or proof primitive.
  - `LV1003` (Error, opt-in): Proof assembly references no production assembly.
  - `LV1004` (Error): Compile-time tautological `Expect.That(...)` assertion.
  - `LV1005` (Error): Verification method returns `Task<T>` or `ValueTask<T>`.
  - `LV1006` (Warning): Non-public or open-generic verification declaration cannot be discovered.
  - `LV1007` (Error): `FixtureLease<TState>` parameter has no matching `[UseFixture<TFixture>]`.

## Compatibility

- Target framework: `netstandard2.0` Roslyn analyzer and source generator package (unsigned for broad host compatibility).
- Runtime execution: Build-time only; ships zero runtime dependencies and enables full NativeAOT in consuming `.NET 11` projects.
- Ships `buildTransitive/LiteVerify.SourceGen.props`.

## Documentation

- [LiteVerify Repository](https://github.com/Litenova-Solutions/LiteVerify)
- [Compile-Time Analyzers](https://github.com/Litenova-Solutions/LiteVerify/blob/main/docs/analyzers.md)
- [How LiteVerify Works](https://github.com/Litenova-Solutions/LiteVerify/blob/main/docs/internals.md)

MIT License. Created and maintained by [LiteNova Solutions](https://www.litenova.solutions).
