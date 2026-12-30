namespace LiteVerify.Abstractions.Attributes;

/// <summary>
///     Supplies compile-time bound dynamic case data to a <see cref="TestAttribute" /> method from a static method
///     or property returning an enumerable of values, tuples, or object arrays without reflection.
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = true, Inherited = false)]
public sealed class CaseSourceAttribute : Attribute
{
    /// <summary>
    ///     Initializes a new instance of the <see cref="CaseSourceAttribute" /> class referencing a static member
    ///     on the declaring verification type or on <paramref name="memberType" />.
    /// </summary>
    /// <param name="memberName">The static method or property name providing case rows.</param>
    /// <param name="memberType">Optional declaring type when the source member lives on another type.</param>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="memberName" /> is <see langword="null" />, empty, or whitespace.
    /// </exception>
    public CaseSourceAttribute(string memberName, Type? memberType = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(memberName);
        MemberName = memberName.Trim();
        MemberType = memberType;
    }

    /// <summary>
    ///     Static method or property name returning case rows.
    /// </summary>
    public string MemberName { get; }

    /// <summary>
    ///     Optional type declaring <see cref="MemberName" />; defaults to the test method's containing type.
    /// </summary>
    public Type? MemberType { get; }
}
