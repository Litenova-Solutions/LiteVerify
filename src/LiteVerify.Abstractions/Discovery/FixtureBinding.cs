using LiteVerify.Abstractions.Fixtures;

namespace LiteVerify.Abstractions.Discovery;

/// <summary>
///     Describes one fixture type and isolation mode leased for a verification descriptor.
/// </summary>
public sealed class FixtureBinding
{
    /// <summary>
    ///     Registered concrete fixture implementation type.
    /// </summary>
    public required Type FixtureType { get; init; }

    /// <summary>
    ///     Requested isolation mode for the fixture lease.
    /// </summary>
    public IsolationMode IsolationMode { get; init; } = IsolationMode.Savepoint;
}
