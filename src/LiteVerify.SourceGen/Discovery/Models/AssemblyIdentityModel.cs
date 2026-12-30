namespace LiteVerify.SourceGen.Discovery.Models;

/// <summary>
///     Value-equatable assembly identity extracted from the compilation so the generator never
///     retains a <see cref="Microsoft.CodeAnalysis.Compilation" /> instance in output stages.
/// </summary>
internal sealed class AssemblyIdentityModel : IEquatable<AssemblyIdentityModel>
{
    /// <summary>
    ///     Stores the simple and full ECMA-335 assembly names.
    /// </summary>
    /// <param name="assemblyName">Simple assembly name.</param>
    /// <param name="assemblyFullName">Full ECMA-335 assembly display name.</param>
    public AssemblyIdentityModel(string assemblyName, string assemblyFullName)
    {
        AssemblyName = assemblyName;
        AssemblyFullName = assemblyFullName;
    }

    /// <summary>
    ///     Simple assembly name.
    /// </summary>
    public string AssemblyName { get; }

    /// <summary>
    ///     Full ECMA-335 assembly display name.
    /// </summary>
    public string AssemblyFullName { get; }

    /// <inheritdoc />
    public bool Equals(AssemblyIdentityModel? other)
    {
        if (ReferenceEquals(this, other))
        {
            return true;
        }

        if (other is null)
        {
            return false;
        }

        return string.Equals(AssemblyName, other.AssemblyName, StringComparison.Ordinal)
            && string.Equals(AssemblyFullName, other.AssemblyFullName, StringComparison.Ordinal);
    }

    /// <inheritdoc />
    public override bool Equals(object? obj) => Equals(obj as AssemblyIdentityModel);

    /// <inheritdoc />
    public override int GetHashCode()
    {
        unchecked
        {
            return (StringComparer.Ordinal.GetHashCode(AssemblyName) * 31)
                + StringComparer.Ordinal.GetHashCode(AssemblyFullName);
        }
    }
}
