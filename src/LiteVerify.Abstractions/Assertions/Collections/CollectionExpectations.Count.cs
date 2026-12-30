using System.Collections;
using System.Globalization;

namespace LiteVerify.Abstractions.Assertions;

/// <summary>
///     Zero-reflection collection and sequence assertion extensions on <see cref="Expectation{TValue}" />.
/// </summary>
public static partial class CollectionExpectations
{
    /// <summary>
    ///     Asserts that the observed collection has zero elements.
    /// </summary>
    /// <typeparam name="TCollection">The collection type.</typeparam>
    /// <param name="expectation">The expectation wrapper.</param>
    /// <param name="because">An optional diagnostic reason.</param>
    [AssertionMethod]
    public static void IsEmpty<TCollection>(this Expectation<TCollection> expectation, string? because = null)
        where TCollection : IEnumerable?
    {
        if (expectation.Actual is null)
        {
            expectation.Fail(because ?? "Expected an empty collection, but it was null.", "<null>", "empty");
            return;
        }

        var count = CountItems(expectation.Actual);
        if (count != 0)
        {
            expectation.Fail(
                because ?? "Expected collection to be empty.",
                $"count={count.ToString(CultureInfo.InvariantCulture)}",
                "count=0");
        }
    }

    /// <summary>
    ///     Asserts that the observed collection contains at least one element.
    /// </summary>
    /// <typeparam name="TCollection">The collection type.</typeparam>
    /// <param name="expectation">The expectation wrapper.</param>
    /// <param name="because">An optional diagnostic reason.</param>
    [AssertionMethod]
    public static void IsNotEmpty<TCollection>(this Expectation<TCollection> expectation, string? because = null)
        where TCollection : IEnumerable?
    {
        if (expectation.Actual is null)
        {
            expectation.Fail(because ?? "Expected collection not to be empty, but it was null.", "<null>", "count>0");
            return;
        }

        if (CountItems(expectation.Actual) == 0)
        {
            expectation.Fail(because ?? "Expected collection not to be empty.", "count=0", "count>0");
        }
    }

    /// <summary>
    ///     Asserts that the observed collection contains exactly <paramref name="expectedCount" /> elements.
    /// </summary>
    /// <typeparam name="TCollection">The collection type.</typeparam>
    /// <param name="expectation">The expectation wrapper.</param>
    /// <param name="expectedCount">The expected element count.</param>
    /// <param name="because">An optional diagnostic reason.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     Thrown when <paramref name="expectedCount" /> is negative.
    /// </exception>
    [AssertionMethod]
    public static void HasCount<TCollection>(
        this Expectation<TCollection> expectation,
        int expectedCount,
        string? because = null)
        where TCollection : IEnumerable?
    {
        ArgumentOutOfRangeException.ThrowIfNegative(expectedCount);
        if (expectation.Actual is null)
        {
            expectation.Fail(
                because ?? "Expected collection with specific count, but it was null.",
                "<null>",
                expectedCount.ToString(CultureInfo.InvariantCulture));
            return;
        }

        var actualCount = CountItems(expectation.Actual);
        if (actualCount != expectedCount)
        {
            expectation.Fail(
                because ?? "Expected collection count to match.",
                actualCount.ToString(CultureInfo.InvariantCulture),
                expectedCount.ToString(CultureInfo.InvariantCulture));
        }
    }

    private static int CountItems(IEnumerable sequence)
    {
        if (sequence is ICollection collection)
        {
            return collection.Count;
        }

        if (sequence is IEnumerable<object> referenceSequence && referenceSequence.TryGetNonEnumeratedCount(out var nonEnumeratedCount))
        {
            return nonEnumeratedCount;
        }

        var count = 0;
        var enumerator = sequence.GetEnumerator();
        try
        {
            while (enumerator.MoveNext())
            {
                count++;
            }
        }
        finally
        {
            (enumerator as IDisposable)?.Dispose();
        }

        return count;
    }
}
