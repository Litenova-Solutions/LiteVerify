namespace LiteVerify.SourceGen.Discovery.Models;

/// <summary>
///     Compile-time fixture binding metadata resolved from <c>[UseFixture&lt;TFixture&gt;]</c>.
/// </summary>
internal sealed class FixtureBindingModel : IEquatable<FixtureBindingModel>
{
    /// <summary>
    ///     Stores the fixture implementation type, state type, and isolation mode.
    /// </summary>
    /// <param name="fixtureTypeFullName">Fully qualified fixture implementation type name.</param>
    /// <param name="fixtureStateFullName">Fully qualified <c>TState</c> type name.</param>
    /// <param name="isolationMode">Requested isolation mode integer value.</param>
    public FixtureBindingModel(
        string fixtureTypeFullName,
        string fixtureStateFullName,
        int isolationMode)
    {
        FixtureTypeFullName = fixtureTypeFullName;
        FixtureStateFullName = fixtureStateFullName;
        IsolationMode = isolationMode;
    }

    /// <summary>
    ///     Fully qualified fixture implementation type name.
    /// </summary>
    public string FixtureTypeFullName { get; }

    /// <summary>
    ///     Fully qualified fixture state type name.
    /// </summary>
    public string FixtureStateFullName { get; }

    /// <summary>
    ///     Isolation mode integer value.
    /// </summary>
    public int IsolationMode { get; }

    /// <inheritdoc />
    public bool Equals(FixtureBindingModel? other)
    {
        if (ReferenceEquals(this, other))
        {
            return true;
        }

        if (other is null)
        {
            return false;
        }

        return IsolationMode == other.IsolationMode
            && string.Equals(FixtureTypeFullName, other.FixtureTypeFullName, StringComparison.Ordinal)
            && string.Equals(FixtureStateFullName, other.FixtureStateFullName, StringComparison.Ordinal);
    }

    /// <inheritdoc />
    public override bool Equals(object? obj) => Equals(obj as FixtureBindingModel);

    /// <inheritdoc />
    public override int GetHashCode()
    {
        unchecked
        {
            var hash = 17;
            hash = (hash * 31) + StringComparer.Ordinal.GetHashCode(FixtureTypeFullName);
            hash = (hash * 31) + StringComparer.Ordinal.GetHashCode(FixtureStateFullName);
            hash = (hash * 31) + IsolationMode;
            return hash;
        }
    }
}
