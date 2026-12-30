using System.Globalization;

namespace LiteVerify.Abstractions.Assertions;

public static partial class CollectionExpectations
{
    /// <summary>
    ///     Asserts that a sequence matches <paramref name="expected" /> element by element in order.
    /// </summary>
    /// <typeparam name="TItem">The element type.</typeparam>
    /// <param name="expectation">The expectation wrapper.</param>
    /// <param name="expected">The expected elements in order.</param>
    /// <param name="because">An optional diagnostic reason.</param>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="expected" /> is <see langword="null" />.
    /// </exception>
    [AssertionMethod]
    public static void SequenceEqual<TItem>(
        this Expectation<IEnumerable<TItem>> expectation,
        IEnumerable<TItem> expected,
        string? because = null)
    {
        CheckSequenceEqual(expectation, expectation.Actual, expected, because);
    }

    /// <summary>
    ///     Asserts that a read-only list matches <paramref name="expected" /> element by element in order.
    /// </summary>
    /// <typeparam name="TItem">The element type.</typeparam>
    /// <param name="expectation">The expectation wrapper.</param>
    /// <param name="expected">The expected elements in order.</param>
    /// <param name="because">An optional diagnostic reason.</param>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="expected" /> is <see langword="null" />.
    /// </exception>
    [AssertionMethod]
    public static void SequenceEqual<TItem>(
        this Expectation<IReadOnlyList<TItem>> expectation,
        IEnumerable<TItem> expected,
        string? because = null)
    {
        CheckSequenceEqual(expectation, expectation.Actual, expected, because);
    }

    /// <summary>
    ///     Asserts that a list matches <paramref name="expected" /> element by element in order.
    /// </summary>
    /// <typeparam name="TItem">The element type.</typeparam>
    /// <param name="expectation">The expectation wrapper.</param>
    /// <param name="expected">The expected elements in order.</param>
    /// <param name="because">An optional diagnostic reason.</param>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="expected" /> is <see langword="null" />.
    /// </exception>
    [AssertionMethod]
    public static void SequenceEqual<TItem>(
        this Expectation<List<TItem>> expectation,
        IEnumerable<TItem> expected,
        string? because = null)
    {
        CheckSequenceEqual(expectation, expectation.Actual, expected, because);
    }

    /// <summary>
    ///     Asserts that an array matches <paramref name="expected" /> element by element in order.
    /// </summary>
    /// <typeparam name="TItem">The element type.</typeparam>
    /// <param name="expectation">The expectation wrapper.</param>
    /// <param name="expected">The expected elements in order.</param>
    /// <param name="because">An optional diagnostic reason.</param>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="expected" /> is <see langword="null" />.
    /// </exception>
    [AssertionMethod]
    public static void SequenceEqual<TItem>(
        this Expectation<TItem[]> expectation,
        IEnumerable<TItem> expected,
        string? because = null)
    {
        CheckSequenceEqual(expectation, expectation.Actual, expected, because);
    }

    private static void CheckSequenceEqual<TCollection, TItem>(
        Expectation<TCollection> expectation,
        IEnumerable<TItem>? actual,
        IEnumerable<TItem> expected,
        string? because)
    {
        ArgumentNullException.ThrowIfNull(expected);
        if (actual is null)
        {
            expectation.Fail(because ?? "Expected sequences to be equal, but actual was null.", "<null>", FormatPreview(expected));
            return;
        }

        var comparer = EqualityComparer<TItem>.Default;
        using var actualEnumerator = actual.GetEnumerator();
        using var expectedEnumerator = expected.GetEnumerator();
        var actualPreview = new List<string>(9);
        var expectedPreview = new List<string>(9);
        var index = 0;

        while (true)
        {
            var hasActual = actualEnumerator.MoveNext();
            var hasExpected = expectedEnumerator.MoveNext();
            if (!hasActual && !hasExpected)
            {
                return;
            }

            if (hasActual && hasExpected)
            {
                var actualItem = actualEnumerator.Current;
                var expectedItem = expectedEnumerator.Current;
                if (!comparer.Equals(actualItem, expectedItem))
                {
                    expectation.Fail(
                        because ?? $"Sequences differed at index {index.ToString(CultureInfo.InvariantCulture)}.",
                        Expectation<TItem>.FormatValue(actualItem),
                        Expectation<TItem>.FormatValue(expectedItem));
                    return;
                }

                if (index < 8)
                {
                    actualPreview.Add(Expectation<TItem>.FormatValue(actualItem));
                    expectedPreview.Add(Expectation<TItem>.FormatValue(expectedItem));
                }

                index++;
                continue;
            }

            var actualCount = index;
            var expectedCount = index;
            if (hasActual)
            {
                actualCount = CaptureRemainingPreview(actualEnumerator, actualPreview, actualCount);
            }
            else
            {
                expectedCount = CaptureRemainingPreview(expectedEnumerator, expectedPreview, expectedCount);
            }

            expectation.Fail(
                because ?? "Expected sequences to have the same length.",
                $"count={actualCount.ToString(CultureInfo.InvariantCulture)} {FormatCapturedPreview(actualPreview, actualCount)}",
                $"count={expectedCount.ToString(CultureInfo.InvariantCulture)} {FormatCapturedPreview(expectedPreview, expectedCount)}");
            return;
        }
    }

    private static int CaptureRemainingPreview<TItem>(
        IEnumerator<TItem> enumerator,
        List<string> preview,
        int count)
    {
        if (count < 8)
        {
            preview.Add(Expectation<TItem>.FormatValue(enumerator.Current));
        }

        count++;
        while (enumerator.MoveNext())
        {
            if (count < 8)
            {
                preview.Add(Expectation<TItem>.FormatValue(enumerator.Current));
            }

            count++;
        }

        return count;
    }
}
