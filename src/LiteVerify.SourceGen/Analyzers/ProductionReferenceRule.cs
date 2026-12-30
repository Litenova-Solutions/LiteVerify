using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace LiteVerify.SourceGen.Analyzers;

/// <summary>
///     Enforces <c>LV1003</c> when <c>LiteVerifyRequireProductionReference</c> is enabled and the
///     verification assembly references no assembly outside BCL and LiteVerify packages.
/// </summary>
internal static class ProductionReferenceRule
{
    /// <summary>
    ///     Checks compilation references using exact or dot-bounded namespace prefixes.
    /// </summary>
    /// <param name="context">The compilation analysis context.</param>
    public static void Analyze(CompilationAnalysisContext context)
    {
        if (!context.Options.AnalyzerConfigOptionsProvider.GlobalOptions.TryGetValue(
                "build_property.LiteVerifyRequireProductionReference",
                out var value) ||
            !string.Equals(value, "true", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        foreach (var reference in context.Compilation.ReferencedAssemblyNames)
        {
            if (!IsFrameworkOrLiteVerifyAssembly(reference.Name))
            {
                return;
            }
        }

        context.ReportDiagnostic(Diagnostic.Create(
            VerificationRulesAnalyzer.MissingProductionReference,
            Location.None,
            context.Compilation.AssemblyName ?? "<unknown>"));
    }

    private static bool IsFrameworkOrLiteVerifyAssembly(string name)
    {
        return string.Equals(name, "System", StringComparison.Ordinal)
            || name.StartsWith("System.", StringComparison.Ordinal)
            || name.StartsWith("Microsoft.", StringComparison.Ordinal)
            || string.Equals(name, "LiteVerify", StringComparison.Ordinal)
            || name.StartsWith("LiteVerify.", StringComparison.Ordinal)
            || string.Equals(name, "netstandard", StringComparison.Ordinal)
            || string.Equals(name, "mscorlib", StringComparison.Ordinal);
    }
}
