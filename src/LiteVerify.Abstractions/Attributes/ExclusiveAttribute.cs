namespace LiteVerify.Abstractions.Attributes;

/// <summary>
///     Declares that a verification class or method requires exclusive access to a named resource lock so
///     tests claiming the same resource never run concurrently while unrelated tests stay parallel.
/// </summary>
/// <remarks>
///     Multiple <see cref="ExclusiveAttribute" /> attributes may be applied to the same class or method; the runner
///     acquires named locks in canonical ordinal order to prevent deadlocks.
/// </remarks>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true, Inherited = true)]
public sealed class ExclusiveAttribute : Attribute
{
    /// <summary>
    ///     Declares an exclusive lock requirement for <paramref name="resourceName" />.
    /// </summary>
    /// <param name="resourceName">The non-empty name of the shared resource lock.</param>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="resourceName" /> is <see langword="null" />, empty, or whitespace.
    /// </exception>
    public ExclusiveAttribute(string resourceName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(resourceName);
        ResourceName = resourceName.Trim();
    }

    /// <summary>
    ///     Canonical name of the shared resource lock.
    /// </summary>
    public string ResourceName { get; }
}
