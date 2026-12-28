namespace LiteVerify.Simulation;

/// <summary>
///     Describes one universal invariant checked after every step of a <see cref="StateMachine{TState}" /> simulation.
/// </summary>
/// <typeparam name="TState">The simulated state type.</typeparam>
public sealed class StateInvariant<TState>
{
    /// <summary>
    ///     Initializes a new instance of the <see cref="StateInvariant{TState}" /> class.
    /// </summary>
    /// <param name="name">Short literal invariant name shown on violation.</param>
    /// <param name="assert">Checks the invariant using <c>Expect.That(...)</c>.</param>
    public StateInvariant(string name, Action<TState> assert)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Name = name;
        Assert = assert ?? throw new ArgumentNullException(nameof(assert));
    }

    /// <summary>
    ///     Literal invariant name.
    /// </summary>
    public string Name { get; }

    /// <summary>
    ///     Assertion delegate verifying this invariant.
    /// </summary>
    public Action<TState> Assert { get; }
}
