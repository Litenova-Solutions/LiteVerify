# LiteVerify.SourceGen

`LiteVerify.SourceGen` provides the build-time Roslyn incremental source generator and diagnostic analyzers (`LV1001` through `LV1007`) for LiteVerify. It emits reflection-free `IVerificationManifest` discovery delegates at compile time and checks determinism, assertion presence, valid return types, and fixture bindings during the build. Install this package in every LiteVerify test project; it runs as a `netstandard2.0` analyzer at compile time with zero runtime dependencies and supports NativeAOT in consuming `.NET 11` projects.

## Installation

Install the package from NuGet:

```bash
dotnet add package LiteVerify.SourceGen
```

## Quick Start

After installing `LiteVerify.SourceGen` in a test project, register the generated manifest in `Program.cs`:

```csharp
using LiteVerify.Generated;
using LiteVerify.TestingPlatform;

return await LiteVerifyApplication.RunAsync(args, builder =>
{
    builder.AddGeneratedManifest();
});
```

To enable `LV1003` and require the verification assembly to reference a production assembly, set the MSBuild property in your `.csproj`:

```xml
<PropertyGroup>
  <LiteVerifyRequireProductionReference>true</LiteVerifyRequireProductionReference>
</PropertyGroup>
```

## Key APIs and Analyzers

- `VerificationManifestGenerator`: Roslyn incremental generator that emits sorted, reflection-free `AddGeneratedManifest()` registration code with stable ECMA-335 test identities (metadata-based identifiers derived from declarations).
- `VerificationRulesAnalyzer`: Diagnostic analyzer enforcing seven rules:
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
- MSBuild integration: Ships `buildTransitive/LiteVerify.SourceGen.props`.

## Documentation

- [LiteVerify Repository](https://github.com/Litenova-Solutions/LiteVerify)
- [Compile-Time Analyzers](https://github.com/Litenova-Solutions/LiteVerify/blob/main/docs/analyzers.md)
- [How LiteVerify Works](https://github.com/Litenova-Solutions/LiteVerify/blob/main/docs/internals.md)

MIT License. Created and maintained by [LiteNova Solutions](https://www.litenova.solutions).
