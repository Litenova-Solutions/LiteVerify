namespace LiteVerify.Abstractions.Attributes;

/// <summary>
///     Marks a public method as a property-based verification check executed across seeded generated inputs
///     with automatic counterexample shrinking.
/// </summary>
/// <remarks>
///     Accept a <see cref="Determinism.PropertyContext" /> parameter to draw deterministic inputs from
///     <see cref="Determinism.PropertyContext.Random" /> scaled by <see cref="Determinism.PropertyContext.Size" />.
///     Any failing case reports its exact 64-bit <see cref="Determinism.Seed" /> so it replays identically with
///     <c>--seed</c>.
/// </remarks>
/// <example>
///     <code>
/// [Property(Cases = 500)]
/// public void SplitRefund_NeverExceedsCapturedAmount(PropertyContext property)
/// {
///     var captured = property.Random.NextInt64(1, 100_000 * property.Size);
///     var first = property.Random.NextInt64(0, captured + 1);
///     var second = property.Random.NextInt64(0, captured - first + 1);
///     Expect.That(first + second).IsAtMost(captured);
/// }
///     </code>
/// </example>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false, Inherited = false)]
public sealed class PropertyAttribute : Attribute
{
    /// <summary>
    ///     Number of generated cases to execute. Defaults to <c>100</c>.
    /// </summary>
    public int Cases { get; init; } = 100;

    /// <summary>
    ///     Optional display name.
    /// </summary>
    public string? DisplayName { get; init; }

    /// <summary>
    ///     Optional skip reason.
    /// </summary>
    public string? Skip { get; init; }

    /// <summary>
    ///     Optional timeout in milliseconds for the full property sweep; zero disables timeouts.
    /// </summary>
    public int TimeoutMilliseconds { get; init; }
}
