using LiteVerify.Abstractions.Determinism;

namespace LiteVerify.Simulation;

/// <summary>
///     Describes one executable transition in a <see cref="StateMachine{TState}" /> simulation.
/// </summary>
/// <typeparam name="TState">The mutable state model exercised by the simulation.</typeparam>
public sealed class StateAction<TState>
{
    /// <summary>
    ///     Initializes a new instance of the <see cref="StateAction{TState}" /> class.
    /// </summary>
    /// <param name="name">Short literal action name recorded in traces and shrunk counterexamples.</param>
    /// <param name="executeAsync">Executes the transition against the state using the step's deterministic context.</param>
    /// <param name="canExecute">Optional guard determining whether this action is eligible in the current state.</param>
    public StateAction(
        string name,
        Func<TState, SimulationContext, CancellationToken, ValueTask> executeAsync,
        Func<TState, bool>? canExecute = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Name = name;
        ExecuteAsync = executeAsync ?? throw new ArgumentNullException(nameof(executeAsync));
        CanExecute = canExecute;
    }

    /// <summary>
    ///     Short literal action name.
    /// </summary>
    public string Name { get; }

    /// <summary>
    ///     Optional precondition guard.
    /// </summary>
    public Func<TState, bool>? CanExecute { get; }

    /// <summary>
    ///     Transition delegate.
    /// </summary>
    public Func<TState, SimulationContext, CancellationToken, ValueTask> ExecuteAsync { get; }
}
