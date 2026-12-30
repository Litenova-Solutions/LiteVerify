using Microsoft.CodeAnalysis;

namespace LiteVerify.SourceGen.Analyzers;

/// <summary>
///     Resolves LiteVerify and BCL <see cref="INamedTypeSymbol" /> instances once per compilation
///     so analyzer rules compare symbols via <see cref="SymbolEqualityComparer.Default" />.
/// </summary>
internal sealed class KnownVerificationSymbols
{
    private KnownVerificationSymbols(Compilation compilation)
    {
        TestAttribute = compilation.GetTypeByMetadataName("LiteVerify.Abstractions.Attributes.TestAttribute");
        SimulationAttribute = compilation.GetTypeByMetadataName("LiteVerify.Abstractions.Attributes.SimulationAttribute");
        PropertyAttribute = compilation.GetTypeByMetadataName("LiteVerify.Abstractions.Attributes.PropertyAttribute");
        TheoremAttribute = compilation.GetTypeByMetadataName("LiteVerify.Abstractions.Attributes.TheoremAttribute");
        AssertionMethodAttribute = compilation.GetTypeByMetadataName("LiteVerify.Abstractions.Assertions.AssertionMethodAttribute");
        UseFixtureAttribute = compilation.GetTypeByMetadataName("LiteVerify.Abstractions.Attributes.UseFixtureAttribute`1");
        TestFixtureInterface = compilation.GetTypeByMetadataName("LiteVerify.Abstractions.Fixtures.ITestFixture`1");
        FixtureLeaseType = compilation.GetTypeByMetadataName("LiteVerify.Abstractions.Fixtures.FixtureLease`1");
        ExpectationType = compilation.GetTypeByMetadataName("LiteVerify.Abstractions.Assertions.Expectation`1");
        StateMachineType = compilation.GetTypeByMetadataName("LiteVerify.Simulation.StateMachine`1");

        TaskType = compilation.GetTypeByMetadataName("System.Threading.Tasks.Task");
        ValueTaskType = compilation.GetTypeByMetadataName("System.Threading.Tasks.ValueTask");
        ThreadType = compilation.GetTypeByMetadataName("System.Threading.Thread");
        GuidType = compilation.GetTypeByMetadataName("System.Guid");
        DateTimeType = compilation.GetTypeByMetadataName("System.DateTime");
        DateTimeOffsetType = compilation.GetTypeByMetadataName("System.DateTimeOffset");
        RandomType = compilation.GetTypeByMetadataName("System.Random");
        EnvironmentType = compilation.GetTypeByMetadataName("System.Environment");
        StopwatchType = compilation.GetTypeByMetadataName("System.Diagnostics.Stopwatch");
        TimeProviderType = compilation.GetTypeByMetadataName("System.TimeProvider");
        RandomNumberGeneratorType = compilation.GetTypeByMetadataName("System.Security.Cryptography.RandomNumberGenerator");
    }

    public INamedTypeSymbol? TestAttribute { get; }

    public INamedTypeSymbol? SimulationAttribute { get; }

    public INamedTypeSymbol? PropertyAttribute { get; }

    public INamedTypeSymbol? TheoremAttribute { get; }

    public INamedTypeSymbol? AssertionMethodAttribute { get; }

    public INamedTypeSymbol? UseFixtureAttribute { get; }

    public INamedTypeSymbol? TestFixtureInterface { get; }

    public INamedTypeSymbol? FixtureLeaseType { get; }

    public INamedTypeSymbol? ExpectationType { get; }

    public INamedTypeSymbol? StateMachineType { get; }

    public INamedTypeSymbol? TaskType { get; }

    public INamedTypeSymbol? ValueTaskType { get; }

    public INamedTypeSymbol? ThreadType { get; }

    public INamedTypeSymbol? GuidType { get; }

    public INamedTypeSymbol? DateTimeType { get; }

    public INamedTypeSymbol? DateTimeOffsetType { get; }

    public INamedTypeSymbol? RandomType { get; }

    public INamedTypeSymbol? EnvironmentType { get; }

    public INamedTypeSymbol? StopwatchType { get; }

    public INamedTypeSymbol? TimeProviderType { get; }

    public INamedTypeSymbol? RandomNumberGeneratorType { get; }

    /// <summary>
    ///     Resolves known symbols for <paramref name="compilation" />.
    /// </summary>
    /// <param name="compilation">The compilation being analyzed.</param>
    /// <returns>The resolved symbol table.</returns>
    public static KnownVerificationSymbols Create(Compilation compilation) => new(compilation);

    /// <summary>
    ///     Indicates whether <paramref name="method" /> carries a LiteVerify verification attribute
    ///     (excluding standalone <c>[Case]</c>) and whether it is a <c>[Simulation]</c> method.
    /// </summary>
    /// <param name="method">The method symbol to inspect.</param>
    /// <param name="isSimulation">Receives <see langword="true" /> when the method has <c>[Simulation]</c>.</param>
    /// <returns><see langword="true" /> when the method is a verification entry point.</returns>
    public bool IsVerificationMethod(IMethodSymbol method, out bool isSimulation)
    {
        isSimulation = false;
        var isVerified = false;

        foreach (var attr in method.GetAttributes())
        {
            var attrClass = attr.AttributeClass;
            if (attrClass is null)
            {
                continue;
            }

            if (MatchesSymbol(attrClass, SimulationAttribute))
            {
                isSimulation = true;
                isVerified = true;
                break;
            }

            if (MatchesSymbol(attrClass, TestAttribute)
                || MatchesSymbol(attrClass, PropertyAttribute)
                || MatchesSymbol(attrClass, TheoremAttribute))
            {
                isVerified = true;
                break;
            }
        }

        return isVerified;
    }

    /// <summary>
    ///     Compares <paramref name="candidate" /> against <paramref name="target" /> using
    ///     <see cref="SymbolEqualityComparer.Default" />.
    /// </summary>
    /// <param name="candidate">The symbol found in user code.</param>
    /// <param name="target">The resolved known symbol, or <see langword="null" /> if absent from the compilation.</param>
    /// <returns><see langword="true" /> when both are non-null and equal.</returns>
    public static bool MatchesSymbol(ISymbol? candidate, ISymbol? target) =>
        candidate is not null && target is not null && SymbolEqualityComparer.Default.Equals(candidate, target);
}
