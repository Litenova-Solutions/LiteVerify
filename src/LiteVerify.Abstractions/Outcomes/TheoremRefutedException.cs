namespace LiteVerify.Abstractions.Outcomes;

/// <summary>
///     Exception raised by a formal verification adapter when an SMT theorem is refuted with a concrete counterexample.
/// </summary>
public sealed class TheoremRefutedException : Exception
{
    /// <summary>
    ///     Initializes a new instance of the <see cref="TheoremRefutedException" /> class.
    /// </summary>
    /// <param name="message">The refutation summary.</param>
    /// <param name="counterexample">The concrete variable assignments refuting the theorem.</param>
    public TheoremRefutedException(string message, IReadOnlyDictionary<string, string> counterexample)
        : base(FormatMessage(message, counterexample))
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        Counterexample = counterexample ?? throw new ArgumentNullException(nameof(counterexample));
    }

    /// <summary>
    ///     Concrete variable assignments that violated the theorem.
    /// </summary>
    public IReadOnlyDictionary<string, string> Counterexample { get; }

    /// <summary>
    ///     Formats the refutation message with its counterexample bindings.
    /// </summary>
    /// <param name="message">The base explanation.</param>
    /// <param name="counterexample">The variable assignments.</param>
    /// <returns>The formatted message.</returns>
    private static string FormatMessage(string message, IReadOnlyDictionary<string, string> counterexample)
    {
        if (counterexample.Count == 0)
        {
            return message;
        }

        var assignments = string.Join(", ", counterexample.Select(pair => $"{pair.Key} = {pair.Value}"));
        return $"{message} Counterexample: {{ {assignments} }}";
    }
}
