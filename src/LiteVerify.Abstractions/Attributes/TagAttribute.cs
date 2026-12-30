namespace LiteVerify.Abstractions.Attributes;

/// <summary>
///     Attaches a consumer-agnostic classification tag to a verification class or method for CLI filtering (<c>--tag</c>).
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true, Inherited = true)]
public sealed class TagAttribute : Attribute
{
    /// <summary>
    ///     Creates a tag annotation for CLI filtering.
    /// </summary>
    /// <param name="name">The non-empty tag name (for example, <c>money</c>, <c>concurrency</c>, or <c>postgres</c>).</param>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="name" /> is <see langword="null" />, empty, or whitespace.
    /// </exception>
    public TagAttribute(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Name = name.Trim();
    }

    /// <summary>
    ///     Tag name.
    /// </summary>
    public string Name { get; }
}
