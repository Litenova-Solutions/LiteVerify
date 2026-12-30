# LiteVerify.Theorems.Z3

`LiteVerify.Theorems.Z3` integrates the Z3 SMT (Satisfiability Modulo Theories) solver into LiteVerify through direct `[LibraryImport("libz3")]` P/Invoke bindings. Install this package when you want to prove arithmetic, rounding, quota, and policy invariants inside `[Theorem]` methods and receive counterexamples when a property can fail. The package targets `.NET 11` (`net11.0`), supports NativeAOT, and loads the native `libz3` library installed on your operating system at runtime.

## Installation

Install the package from NuGet:

```bash
dotnet add package LiteVerify.Theorems.Z3
```

You also need the native `libz3` runtime library on your OS (for example `apt install libz3-4` on Debian/Ubuntu, `brew install z3` on macOS, or `z3.dll` on Windows).

## Quick Start

Enable Z3 registration in `Program.cs`:

```csharp
using LiteVerify.Generated;
using LiteVerify.TestingPlatform;
using LiteVerify.Theorems.Z3;

return await LiteVerifyApplication.RunAsync(args, builder =>
{
    builder
        .AddGeneratedManifest()
        .UseZ3();
});
```

Write a `[Theorem]` method that accepts an injected `SmtSolver`:

```csharp
using LiteVerify.Abstractions.Attributes;
using LiteVerify.Theorems.Z3.Solving;

public sealed class PricingTheorems
{
    [Theorem]
    public void Vat_NeverExceedsNetAmount(SmtSolver solver)
    {
        var amount = solver.Variable("amount_cents");
        var vat = ((amount * 2100) + 5000) / 10000;

        solver.Assume(amount > 0 & amount <= 10_000_000L);
        solver.Prove(vat >= 0 & vat <= amount);
    }
}
```

## Key APIs

- `LiteVerifyZ3Extensions.UseZ3`: Registers a new `SmtSolver` instance for each `[Theorem]` execution.
- `SmtSolver`: Single-use solver exposing `SmtSolver(TimeSpan? timeout)`, `Interrupt()`, `Variable`, `Const`, `IfThenElse`, `Assume`, `Prove`, and `Check`. Push/pop scoping isolates repeated checks so assertions do not leak between them.
- `IntTerm` and `BoolTerm`: Typed symbolic integer and boolean expression structs with overloaded arithmetic and logical operators.
- `ProofOutcome`: Closed result hierarchy describing proven invariants, counterexamples, or unknown results.

## Compatibility

- Target framework: `.NET 11` (`net11.0`).
- NativeAOT: Yes (`IsAotCompatible` and `EnableTrimAnalyzer` enabled).
- Native dependency: Resolves `libz3.so.4`, `libz3.so`, `libz3.dylib`, `libz3.dll`, or `z3.dll` at runtime.

## Documentation

- [LiteVerify Repository](https://github.com/Litenova-Solutions/LiteVerify)
- [Formal Verification](https://github.com/Litenova-Solutions/LiteVerify/blob/main/docs/formal-verification.md)

MIT License. Created and maintained by [LiteNova Solutions](https://www.litenova.solutions).
