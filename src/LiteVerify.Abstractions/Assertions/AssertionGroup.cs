using System.Runtime.CompilerServices;

namespace LiteVerify.Abstractions.Assertions;

/// <summary>
///     Collects multiple expectations so every failure in a group is reported together.
/// </summary>
public sealed class AssertionGroup
{
    /// <summary>
    ///     Stores collected failures inside this group.
    /// </summary>
    private readonly List<AssertionFailure> _failures = [];

    /// <summary>
    ///     Failures collected so far.
    /// </summary>
    public IReadOnlyList<AssertionFailure> Failures => _failures;

    /// <summary>
    ///     Creates an expectation bound to this group.
    /// </summary>
    /// <typeparam name="TValue">The type of the observed value.</typeparam>
    /// <param name="actual">The observed value.</param>
    /// <param name="expression">The caller-captured C# expression.</param>
    /// <returns>A zero-allocation expectation targeting this group.</returns>
    public Expectation<TValue> That<TValue>(
        TValue actual,
        [CallerArgumentExpression(nameof(actual))] string expression = "")
    {
        return new Expectation<TValue>(actual, expression, this);
    }

    /// <summary>
    ///     Records a failure inside this group.
    /// </summary>
    /// <param name="failure">The failure to record.</param>
    internal void Record(AssertionFailure failure)
    {
        ArgumentNullException.ThrowIfNull(failure);
        _failures.Add(failure);
    }

    /// <summary>
    ///     Throws an <see cref="AssertionException" /> when any failure was collected.
    /// </summary>
    internal void ThrowIfFailed()
    {
        if (_failures.Count > 0)
        {
            throw new AssertionException(_failures.ToArray());
        }
    }
}
