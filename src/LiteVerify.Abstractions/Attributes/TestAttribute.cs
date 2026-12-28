namespace LiteVerify.Abstractions.Attributes;

/// <summary>
///     Marks a public method as a deterministic LiteVerify test discovered at compile time.
/// </summary>
/// <remarks>
///     Combine with one or more <see cref="CaseAttribute" /> annotations for explicit tabular inputs and with
///     <see cref="UseFixtureAttribute{TFixture}" /> to lease isolated reusable state. Methods marked with this
///     attribute are validated by analyzer <c>LV1002</c> to confirm they perform at least one assertion or proof.
/// </remarks>
/// <example>
///     <code>
/// [Test]
/// [Case(1000, 2100, 210)]
/// public void HalfUpVat_MatchesExpectedCents(long netCents, long vatRateBps, long expectedVatCents)
/// {
///     var vatCents = ((netCents * vatRateBps) + 5000) / 10000;
///     Expect.That(vatCents).IsEqualTo(expectedVatCents);
/// }
///     </code>
/// </example>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false, Inherited = false)]
public sealed class TestAttribute : Attribute
{
    /// <summary>
    ///     Optional human-readable display name.
    /// </summary>
    public string? DisplayName { get; init; }

    /// <summary>
    ///     Optional skip reason; when non-empty, the test is skipped.
    /// </summary>
    public string? Skip { get; init; }

    /// <summary>
    ///     Optional timeout in milliseconds.
    /// </summary>
    public int TimeoutMilliseconds { get; init; }
}
