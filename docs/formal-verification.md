# Formal Verification

LiteVerify integrates SMT theorem proving as a first-class verification primitive (`[Theorem]`) alongside `[Test]`, `[Property]`, and `[Simulation]`. `LiteVerify.Theorems.Z3` calls native `libz3` directly via source-generated `[LibraryImport("libz3")]` bindings so theorems publish cleanly with `<PublishAot>true</PublishAot>` and zero reflection.

## Installing `libz3`

`LiteVerify.Theorems.Z3` does not redistribute native binaries inside the NuGet package. At runtime, its `NativeLibrary` resolver probes `libz3.so.4`, `libz3.so`, `libz3.dylib`, `libz3.dll`, and `z3.dll` from standard OS library search paths or next to your test executable.

| Platform | Installation Command |
| :--- | :--- |
| Ubuntu / Debian | `sudo apt-get install libz3-dev` |
| Fedora / RHEL | `sudo dnf install z3-libs` |
| macOS (Homebrew) | `brew install z3` |
| Windows (winget) | `winget install Microsoft.Z3` (add Z3's `bin` folder to `PATH` or copy `libz3.dll` beside the executable) |

## Registering Z3

Register the solver on `LiteVerifyBuilder` in `Program.cs`:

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

Each `[Theorem]` method receives a fresh `SmtSolver` instance that the runner disposes automatically after execution. When constructing a solver manually, pass an optional timeout with `new SmtSolver(TimeSpan? timeout)` and call `Interrupt()` to cancel an in-flight Z3 check cooperatively.

## Writing Theorems

Declare symbolic integer variables (`solver.Variable(...)`), constrain the valid domain with `solver.Assume(...)`, express exact arithmetic over `IntTerm` and `BoolTerm`, and call `solver.Prove(...)` or `solver.Check(...)`:

```csharp
[Theorem]
public void CreditNoteVat_NeverExceedsInvoiceVat(SmtSolver solver)
{
    var invoiceNet = solver.Variable("invoice_net_cents");
    var creditNet = solver.Variable("credit_net_cents");
    var vatRateBps = solver.Variable("vat_rate_bps");

    solver.Assume(invoiceNet > 0 & invoiceNet <= 10_000_000_000L);
    solver.Assume(creditNet > 0 & creditNet <= invoiceNet);
    solver.Assume(vatRateBps >= 0 & vatRateBps <= 3000);

    var invoiceVat = ((invoiceNet * vatRateBps) + 5000) / 10000;
    var creditVat = ((creditNet * vatRateBps) + 5000) / 10000;

    solver.Prove(
        creditVat >= 0 & creditVat <= invoiceVat,
        "Credit note VAT must never exceed invoiced VAT.");
}
```

### Proof Outcomes (`ProofOutcome`)

`solver.Check(BoolTerm)` isolates each call with Z3 push/pop scopes so repeated `Check(...)` calls on the same solver do not leak negated theorem assertions across checks, and returns a closed `ProofOutcome` hierarchy without throwing:

- `ProofOutcome.Proved`: Z3 proved that the negation of the theorem is unsatisfiable (`UNSAT`), so no input in the assumed domain violates it.
- `ProofOutcome.Counterexample`: Z3 found a satisfiable violation (`SAT`) and populated `Assignments` with concrete values for every declared variable.
- `ProofOutcome.Unknown`: Z3 could not decide the formula within its solver strategy (`Reason` describes why).

`solver.Prove(BoolTerm, string?)` wraps `Check` and throws `TheoremRefutedException` on `Counterexample` (mapped to `TestOutcome.Refuted`) or `InvalidOperationException` on `Unknown`.

## Structured Traces (`ITraceSink`)

`LiteVerify.Abstractions` exposes `ITraceSink` and `TraceEvent` on every `SimulationContext` so simulations record chronological state transitions that can be inspected in failure diagnostics or exported for external formal trace validation tools.
