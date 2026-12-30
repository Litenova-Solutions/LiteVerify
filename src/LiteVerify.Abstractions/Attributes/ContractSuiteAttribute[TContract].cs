namespace LiteVerify.Abstractions.Attributes;

/// <summary>
///     Composes all public verification methods declared on <typeparamref name="TContract" /> onto the annotated
///     concrete suite class at compile time with zero reflection, inheriting the concrete class's tags, fixtures,
///     and exclusive resource locks.
/// </summary>
/// <typeparam name="TContract">The reusable contract suite class whose verification methods are composed.</typeparam>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = true, Inherited = false)]
public sealed class ContractSuiteAttribute<TContract> : Attribute
    where TContract : class
{
}
