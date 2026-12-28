namespace LiteVerify.Abstractions.Attributes;

/// <summary>
///     Attaches a consumer-agnostic classification tag to a verification class or method for CLI filtering (<c>--tag</c>).
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true, Inherited = false)]
public sealed class TagAttribute : Attribute
{
    /// <summary>
    ///     Initializes a new instance of the <see cref="TagAttribute" /> class.
    /// </summary>
    /// <param name="name">The non-empty tag name (for example, <c>money</c>, <c>concurrency</c>, or <c>postgres</c>).</param>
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
