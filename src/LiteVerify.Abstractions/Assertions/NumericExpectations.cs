using System.Globalization;

namespace LiteVerify.Abstractions.Assertions;

/// <summary>
///     Numeric and temporal tolerance assertion extensions on <see cref="Expectation{TValue}" />.
/// </summary>
public static class NumericExpectations
{
    /// <summary>
    ///     Asserts that a floating-point value is within <paramref name="tolerance" /> of <paramref name="expected" />.
    /// </summary>
    /// <param name="expectation">The expectation wrapper.</param>
    /// <param name="expected">The target value.</param>
    /// <param name="tolerance">The non-negative inclusive tolerance.</param>
    /// <param name="because">An optional diagnostic reason.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     Thrown when <paramref name="tolerance" /> is negative.
    /// </exception>
    [AssertionMethod]
    public static void IsCloseTo(
        this Expectation<double> expectation,
        double expected,
        double tolerance,
        string? because = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(tolerance);
        if (double.IsNaN(expectation.Actual)
            || double.IsNaN(expected)
            || double.IsInfinity(expectation.Actual)
            || double.IsInfinity(expected)
            || !(Math.Abs(expectation.Actual - expected) <= tolerance))
        {
            expectation.Fail(
                because ?? "Expected double value within tolerance.",
                expectation.Actual.ToString("R", CultureInfo.InvariantCulture),
                $"{expected.ToString("R", CultureInfo.InvariantCulture)} +/- {tolerance.ToString("R", CultureInfo.InvariantCulture)}");
        }
    }

    /// <summary>
    ///     Asserts that a decimal value is within <paramref name="tolerance" /> of <paramref name="expected" />.
    /// </summary>
    /// <param name="expectation">The expectation wrapper.</param>
    /// <param name="expected">The target value.</param>
    /// <param name="tolerance">The non-negative inclusive tolerance.</param>
    /// <param name="because">An optional diagnostic reason.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     Thrown when <paramref name="tolerance" /> is negative.
    /// </exception>
    [AssertionMethod]
    public static void IsCloseTo(
        this Expectation<decimal> expectation,
        decimal expected,
        decimal tolerance,
        string? because = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(tolerance);
        bool isWithinTolerance;
        try
        {
            isWithinTolerance = Math.Abs(expectation.Actual - expected) <= tolerance;
        }
        catch (OverflowException)
        {
            isWithinTolerance = false;
        }

        if (!isWithinTolerance)
        {
            expectation.Fail(
                because ?? "Expected decimal value within tolerance.",
                expectation.Actual.ToString(CultureInfo.InvariantCulture),
                $"{expected.ToString(CultureInfo.InvariantCulture)} +/- {tolerance.ToString(CultureInfo.InvariantCulture)}");
        }
    }

    /// <summary>
    ///     Asserts that a <see cref="TimeSpan" /> is within <paramref name="tolerance" /> of <paramref name="expected" />.
    /// </summary>
    /// <param name="expectation">The expectation wrapper.</param>
    /// <param name="expected">The target duration.</param>
    /// <param name="tolerance">The non-negative inclusive tolerance.</param>
    /// <param name="because">An optional diagnostic reason.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     Thrown when <paramref name="tolerance" /> is less than <see cref="TimeSpan.Zero" />.
    /// </exception>
    [AssertionMethod]
    public static void IsCloseTo(
        this Expectation<TimeSpan> expectation,
        TimeSpan expected,
        TimeSpan tolerance,
        string? because = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(tolerance, TimeSpan.Zero);
        var diffTicks = (Int128)expectation.Actual.Ticks - (Int128)expected.Ticks;
        if (diffTicks < 0)
        {
            diffTicks = -diffTicks;
        }

        if (diffTicks > (Int128)tolerance.Ticks)
        {
            expectation.Fail(
                because ?? "Expected duration within tolerance.",
                expectation.Actual.ToString(),
                $"{expected} +/- {tolerance}");
        }
    }

    /// <summary>
    ///     Asserts that a <see cref="DateTimeOffset" /> is within <paramref name="tolerance" /> of <paramref name="expected" />.
    /// </summary>
    /// <param name="expectation">The expectation wrapper.</param>
    /// <param name="expected">The target instant.</param>
    /// <param name="tolerance">The non-negative inclusive tolerance.</param>
    /// <param name="because">An optional diagnostic reason.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     Thrown when <paramref name="tolerance" /> is less than <see cref="TimeSpan.Zero" />.
    /// </exception>
    [AssertionMethod]
    public static void IsCloseTo(
        this Expectation<DateTimeOffset> expectation,
        DateTimeOffset expected,
        TimeSpan tolerance,
        string? because = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(tolerance, TimeSpan.Zero);
        var diffTicks = (Int128)expectation.Actual.Ticks - (Int128)expected.Ticks;
        if (diffTicks < 0)
        {
            diffTicks = -diffTicks;
        }

        if (diffTicks > (Int128)tolerance.Ticks)
        {
            expectation.Fail(
                because ?? "Expected timestamp within tolerance.",
                expectation.Actual.ToString("O", CultureInfo.InvariantCulture),
                $"{expected.ToString("O", CultureInfo.InvariantCulture)} +/- {tolerance}");
        }
    }
}
