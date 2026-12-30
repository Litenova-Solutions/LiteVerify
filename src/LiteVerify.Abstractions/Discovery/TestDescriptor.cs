using LiteVerify.Abstractions.Execution;
using LiteVerify.Abstractions.Fixtures;

namespace LiteVerify.Abstractions.Discovery;

/// <summary>
///     Compile-time generated metadata and direct invocation delegate for one verifiable item.
/// </summary>
public sealed class TestDescriptor
{
    /// <summary>
    ///     Unique stable identifier for this test item.
    /// </summary>
    public required TestId Id { get; init; }

    /// <summary>
    ///     Human-readable display name shown in IDEs and reports.
    /// </summary>
    public required string DisplayName { get; init; }

    /// <summary>
    ///     Verification primitive kind.
    /// </summary>
    public required TestKind Kind { get; init; }

    /// <summary>
    ///     Full assembly name containing the test method (ECMA-335).
    /// </summary>
    public required string AssemblyFullName { get; init; }

    /// <summary>
    ///     Simple assembly name containing the test method, used for tree-node filtering.
    /// </summary>
    public string AssemblyName { get; init; } = string.Empty;

    /// <summary>
    ///     Namespace declaring the test type.
    /// </summary>
    public required string Namespace { get; init; }

    /// <summary>
    ///     Declaring type name.
    /// </summary>
    public required string TypeName { get; init; }

    /// <summary>
    ///     Test method name.
    /// </summary>
    public required string MethodName { get; init; }

    /// <summary>
    ///     Generic arity of the test method.
    /// </summary>
    public int MethodArity { get; init; }

    /// <summary>
    ///     ECMA-335 full parameter type names of the test method.
    /// </summary>
    public required IReadOnlyList<string> ParameterTypeFullNames { get; init; }

    /// <summary>
    ///     ECMA-335 return type full name of the test method.
    /// </summary>
    public required string ReturnTypeFullName { get; init; }

    /// <summary>
    ///     Compile-time source location of the test method.
    /// </summary>
    public required SourceLocation Location { get; init; }

    /// <summary>
    ///     Zero-reflection delegate that invokes this test item.
    /// </summary>
    public required Func<TestExecutionContext, ValueTask> InvokeAsync { get; init; }

    /// <summary>
    ///     Optional skip reason; when non-empty, execution skips this item.
    /// </summary>
    public string? SkipReason { get; init; }

    /// <summary>
    ///     Optional fixture type leased for this test item.
    /// </summary>
    public Type? FixtureType { get; init; }

    /// <summary>
    ///     Requested fixture isolation mode.
    /// </summary>
    public IsolationMode IsolationMode { get; init; } = IsolationMode.Savepoint;

    /// <summary>
    ///     Number of runs or cases for property and simulation descriptors.
    /// </summary>
    public int Runs { get; init; } = 1;

    /// <summary>
    ///     Maximum logical step budget for simulation descriptors.
    /// </summary>
    public int MaxSteps { get; init; }

    /// <summary>
    ///     Optional per-test timeout in milliseconds.
    /// </summary>
    public int TimeoutMilliseconds { get; init; }

    /// <summary>
    ///     Classification tags attached via <c>[Tag("...")]</c>.
    /// </summary>
    public IReadOnlyList<string> Tags { get; init; } = [];

    /// <summary>
    ///     All fixture bindings declared for this verification item.
    /// </summary>
    public IReadOnlyList<FixtureBinding> Fixtures { get; init; } = [];

    /// <summary>
    ///     Named resource locks acquired exclusively during execution via <c>[Exclusive("...")]</c>.
    /// </summary>
    public IReadOnlyList<string> ExclusiveResources { get; init; } = [];
}
