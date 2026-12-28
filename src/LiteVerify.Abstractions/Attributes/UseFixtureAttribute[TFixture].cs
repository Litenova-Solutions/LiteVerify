using LiteVerify.Abstractions.Fixtures;

namespace LiteVerify.Abstractions.Attributes;

/// <summary>
///     Declares that a verification method or class leases an isolated <see cref="ITestFixture{TState}" />
///     instance using the specified <see cref="IsolationMode" />.
/// </summary>
/// <remarks>
///     The fixture type <typeparamref name="TFixture" /> must be registered on the verification builder at startup.
///     Accept a <see cref="FixtureLease{TState}" /> parameter in the test method to access the isolated state;
///     the runner disposes the lease automatically when the test finishes.
/// </remarks>
/// <typeparam name="TFixture">The fixture type providing the leased state.</typeparam>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
public sealed class UseFixtureAttribute<TFixture> : Attribute
{
    /// <summary>
    ///     Isolation mode requested from the fixture. Defaults to <see cref="IsolationMode.Savepoint" />.
    /// </summary>
    public IsolationMode Isolation { get; init; } = IsolationMode.Savepoint;
}
