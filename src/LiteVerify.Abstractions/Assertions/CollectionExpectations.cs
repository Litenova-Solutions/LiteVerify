using System.Collections;
using System.Globalization;

namespace LiteVerify.Abstractions.Assertions;

/// <summary>
///     Zero-reflection collection and sequence assertion extensions on <see cref="Expectation{TValue}" />.
/// </summary>
public static class CollectionExpectations
{
    /// <summary>
    ///     Asserts that the observed collection has zero elements.
    /// </summary>
    /// <typeparam name="TCollection">The collection type.</typeparam>
    /// <param name="expectation">The expectation wrapper.</param>
    /// <param name="because">An optional diagnostic reason.</param>
    [AssertionMethod]
    public static void IsEmpty<TCollection>(this Expectation<TCollection> expectation, string? because = null)
        where TCollection : IEnumerable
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
        where TCollection : IEnumerable
    {
        if (expectation.Actual is null || CountItems(expectation.Actual) == 0)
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
        where TCollection : IEnumerable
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

    /// <summary>
    ///     Asserts that a sequence contains <paramref name="expectedItem" />.
    /// </summary>
    /// <typeparam name="TItem">The element type.</typeparam>
    /// <param name="expectation">The expectation wrapper.</param>
    /// <param name="expectedItem">The item that must be present.</param>
    /// <param name="because">An optional diagnostic reason.</param>
    [AssertionMethod]
    public static void ContainsItem<TItem>(
        this Expectation<IEnumerable<TItem>> expectation,
        TItem expectedItem,
        string? because = null)
    {
        CheckContains(expectation, expectation.Actual, expectedItem, because);
    }

    /// <summary>
    ///     Asserts that a read-only list contains <paramref name="expectedItem" />.
    /// </summary>
    /// <typeparam name="TItem">The element type.</typeparam>
    /// <param name="expectation">The expectation wrapper.</param>
    /// <param name="expectedItem">The item that must be present.</param>
    /// <param name="because">An optional diagnostic reason.</param>
    [AssertionMethod]
    public static void ContainsItem<TItem>(
        this Expectation<IReadOnlyList<TItem>> expectation,
        TItem expectedItem,
        string? because = null)
    {
        CheckContains(expectation, expectation.Actual, expectedItem, because);
    }

    /// <summary>
    ///     Asserts that a list contains <paramref name="expectedItem" />.
    /// </summary>
    /// <typeparam name="TItem">The element type.</typeparam>
    /// <param name="expectation">The expectation wrapper.</param>
    /// <param name="expectedItem">The item that must be present.</param>
    /// <param name="because">An optional diagnostic reason.</param>
    [AssertionMethod]
    public static void ContainsItem<TItem>(
        this Expectation<List<TItem>> expectation,
        TItem expectedItem,
        string? because = null)
    {
        CheckContains(expectation, expectation.Actual, expectedItem, because);
    }

    /// <summary>
    ///     Asserts that an array contains <paramref name="expectedItem" />.
    /// </summary>
    /// <typeparam name="TItem">The element type.</typeparam>
    /// <param name="expectation">The expectation wrapper.</param>
    /// <param name="expectedItem">The item that must be present.</param>
    /// <param name="because">An optional diagnostic reason.</param>
    [AssertionMethod]
    public static void ContainsItem<TItem>(
        this Expectation<TItem[]> expectation,
        TItem expectedItem,
        string? because = null)
    {
        CheckContains(expectation, expectation.Actual, expectedItem, because);
    }

    /// <summary>
    ///     Asserts that a sequence does not contain <paramref name="unexpectedItem" />.
    /// </summary>
    /// <typeparam name="TItem">The element type.</typeparam>
    /// <param name="expectation">The expectation wrapper.</param>
    /// <param name="unexpectedItem">The item that must be absent.</param>
    /// <param name="because">An optional diagnostic reason.</param>
    [AssertionMethod]
    public static void DoesNotContainItem<TItem>(
        this Expectation<IEnumerable<TItem>> expectation,
        TItem unexpectedItem,
        string? because = null)
    {
        CheckDoesNotContain(expectation, expectation.Actual, unexpectedItem, because);
    }

    /// <summary>
    ///     Asserts that a read-only list does not contain <paramref name="unexpectedItem" />.
    /// </summary>
    /// <typeparam name="TItem">The element type.</typeparam>
    /// <param name="expectation">The expectation wrapper.</param>
    /// <param name="unexpectedItem">The item that must be absent.</param>
    /// <param name="because">An optional diagnostic reason.</param>
    [AssertionMethod]
    public static void DoesNotContainItem<TItem>(
        this Expectation<IReadOnlyList<TItem>> expectation,
        TItem unexpectedItem,
        string? because = null)
    {
        CheckDoesNotContain(expectation, expectation.Actual, unexpectedItem, because);
    }

    /// <summary>
    ///     Asserts that a list does not contain <paramref name="unexpectedItem" />.
    /// </summary>
    /// <typeparam name="TItem">The element type.</typeparam>
    /// <param name="expectation">The expectation wrapper.</param>
    /// <param name="unexpectedItem">The item that must be absent.</param>
    /// <param name="because">An optional diagnostic reason.</param>
    [AssertionMethod]
    public static void DoesNotContainItem<TItem>(
        this Expectation<List<TItem>> expectation,
        TItem unexpectedItem,
        string? because = null)
    {
        CheckDoesNotContain(expectation, expectation.Actual, unexpectedItem, because);
    }

    /// <summary>
    ///     Asserts that an array does not contain <paramref name="unexpectedItem" />.
    /// </summary>
    /// <typeparam name="TItem">The element type.</typeparam>
    /// <param name="expectation">The expectation wrapper.</param>
    /// <param name="unexpectedItem">The item that must be absent.</param>
    /// <param name="because">An optional diagnostic reason.</param>
    [AssertionMethod]
    public static void DoesNotContainItem<TItem>(
        this Expectation<TItem[]> expectation,
        TItem unexpectedItem,
        string? because = null)
    {
        CheckDoesNotContain(expectation, expectation.Actual, unexpectedItem, because);
    }

    /// <summary>
    ///     Asserts that a sequence contains exactly one element and returns it.
    /// </summary>
    /// <typeparam name="TItem">The element type.</typeparam>
    /// <param name="expectation">The expectation wrapper.</param>
    /// <param name="because">An optional diagnostic reason.</param>
    /// <returns>The sole element in the sequence.</returns>
    /// <exception cref="AssertionException">
    ///     Thrown when the sequence is <see langword="null" /> or does not contain exactly one element.
    /// </exception>
    [AssertionMethod]
    public static TItem ContainsSingle<TItem>(
        this Expectation<IEnumerable<TItem>> expectation,
        string? because = null)
    {
        return CheckSingle(expectation, expectation.Actual, because);
    }

    /// <summary>
    ///     Asserts that a read-only list contains exactly one element and returns it.
    /// </summary>
    /// <typeparam name="TItem">The element type.</typeparam>
    /// <param name="expectation">The expectation wrapper.</param>
    /// <param name="because">An optional diagnostic reason.</param>
    /// <returns>The sole element in the list.</returns>
    /// <exception cref="AssertionException">
    ///     Thrown when the list is <see langword="null" /> or does not contain exactly one element.
    /// </exception>
    [AssertionMethod]
    public static TItem ContainsSingle<TItem>(
        this Expectation<IReadOnlyList<TItem>> expectation,
        string? because = null)
    {
        return CheckSingle(expectation, expectation.Actual, because);
    }

    /// <summary>
    ///     Asserts that a list contains exactly one element and returns it.
    /// </summary>
    /// <typeparam name="TItem">The element type.</typeparam>
    /// <param name="expectation">The expectation wrapper.</param>
    /// <param name="because">An optional diagnostic reason.</param>
    /// <returns>The sole element in the list.</returns>
    /// <exception cref="AssertionException">
    ///     Thrown when the list is <see langword="null" /> or does not contain exactly one element.
    /// </exception>
    [AssertionMethod]
    public static TItem ContainsSingle<TItem>(
        this Expectation<List<TItem>> expectation,
        string? because = null)
    {
        return CheckSingle(expectation, expectation.Actual, because);
    }

    /// <summary>
    ///     Asserts that an array contains exactly one element and returns it.
    /// </summary>
    /// <typeparam name="TItem">The element type.</typeparam>
    /// <param name="expectation">The expectation wrapper.</param>
    /// <param name="because">An optional diagnostic reason.</param>
    /// <returns>The sole element in the array.</returns>
    /// <exception cref="AssertionException">
    ///     Thrown when the array is <see langword="null" /> or does not contain exactly one element.
    /// </exception>
    [AssertionMethod]
    public static TItem ContainsSingle<TItem>(
        this Expectation<TItem[]> expectation,
        string? because = null)
    {
        return CheckSingle(expectation, expectation.Actual, because);
    }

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

    /// <summary>
    ///     Asserts that every element in a sequence satisfies <paramref name="predicate" />.
    /// </summary>
    /// <typeparam name="TItem">The element type.</typeparam>
    /// <param name="expectation">The expectation wrapper.</param>
    /// <param name="predicate">The predicate that every element must satisfy.</param>
    /// <param name="because">An optional diagnostic reason.</param>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="predicate" /> is <see langword="null" />.
    /// </exception>
    [AssertionMethod]
    public static void All<TItem>(
        this Expectation<IEnumerable<TItem>> expectation,
        Func<TItem, bool> predicate,
        string? because = null)
    {
        CheckAll(expectation, expectation.Actual, predicate, because);
    }

    /// <summary>
    ///     Asserts that every element in a read-only list satisfies <paramref name="predicate" />.
    /// </summary>
    /// <typeparam name="TItem">The element type.</typeparam>
    /// <param name="expectation">The expectation wrapper.</param>
    /// <param name="predicate">The predicate that every element must satisfy.</param>
    /// <param name="because">An optional diagnostic reason.</param>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="predicate" /> is <see langword="null" />.
    /// </exception>
    [AssertionMethod]
    public static void All<TItem>(
        this Expectation<IReadOnlyList<TItem>> expectation,
        Func<TItem, bool> predicate,
        string? because = null)
    {
        CheckAll(expectation, expectation.Actual, predicate, because);
    }

    /// <summary>
    ///     Asserts that every element in a list satisfies <paramref name="predicate" />.
    /// </summary>
    /// <typeparam name="TItem">The element type.</typeparam>
    /// <param name="expectation">The expectation wrapper.</param>
    /// <param name="predicate">The predicate that every element must satisfy.</param>
    /// <param name="because">An optional diagnostic reason.</param>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="predicate" /> is <see langword="null" />.
    /// </exception>
    [AssertionMethod]
    public static void All<TItem>(
        this Expectation<List<TItem>> expectation,
        Func<TItem, bool> predicate,
        string? because = null)
    {
        CheckAll(expectation, expectation.Actual, predicate, because);
    }

    /// <summary>
    ///     Asserts that every element in an array satisfies <paramref name="predicate" />.
    /// </summary>
    /// <typeparam name="TItem">The element type.</typeparam>
    /// <param name="expectation">The expectation wrapper.</param>
    /// <param name="predicate">The predicate that every element must satisfy.</param>
    /// <param name="because">An optional diagnostic reason.</param>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="predicate" /> is <see langword="null" />.
    /// </exception>
    [AssertionMethod]
    public static void All<TItem>(
        this Expectation<TItem[]> expectation,
        Func<TItem, bool> predicate,
        string? because = null)
    {
        CheckAll(expectation, expectation.Actual, predicate, because);
    }

    /// <summary>
    ///     Asserts that at least one element in a sequence satisfies <paramref name="predicate" />.
    /// </summary>
    /// <typeparam name="TItem">The element type.</typeparam>
    /// <param name="expectation">The expectation wrapper.</param>
    /// <param name="predicate">The predicate at least one element must satisfy.</param>
    /// <param name="because">An optional diagnostic reason.</param>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="predicate" /> is <see langword="null" />.
    /// </exception>
    [AssertionMethod]
    public static void Any<TItem>(
        this Expectation<IEnumerable<TItem>> expectation,
        Func<TItem, bool> predicate,
        string? because = null)
    {
        CheckAny(expectation, expectation.Actual, predicate, because);
    }

    /// <summary>
    ///     Asserts that at least one element in a read-only list satisfies <paramref name="predicate" />.
    /// </summary>
    /// <typeparam name="TItem">The element type.</typeparam>
    /// <param name="expectation">The expectation wrapper.</param>
    /// <param name="predicate">The predicate at least one element must satisfy.</param>
    /// <param name="because">An optional diagnostic reason.</param>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="predicate" /> is <see langword="null" />.
    /// </exception>
    [AssertionMethod]
    public static void Any<TItem>(
        this Expectation<IReadOnlyList<TItem>> expectation,
        Func<TItem, bool> predicate,
        string? because = null)
    {
        CheckAny(expectation, expectation.Actual, predicate, because);
    }

    /// <summary>
    ///     Asserts that at least one element in a list satisfies <paramref name="predicate" />.
    /// </summary>
    /// <typeparam name="TItem">The element type.</typeparam>
    /// <param name="expectation">The expectation wrapper.</param>
    /// <param name="predicate">The predicate at least one element must satisfy.</param>
    /// <param name="because">An optional diagnostic reason.</param>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="predicate" /> is <see langword="null" />.
    /// </exception>
    [AssertionMethod]
    public static void Any<TItem>(
        this Expectation<List<TItem>> expectation,
        Func<TItem, bool> predicate,
        string? because = null)
    {
        CheckAny(expectation, expectation.Actual, predicate, because);
    }

    /// <summary>
    ///     Asserts that at least one element in an array satisfies <paramref name="predicate" />.
    /// </summary>
    /// <typeparam name="TItem">The element type.</typeparam>
    /// <param name="expectation">The expectation wrapper.</param>
    /// <param name="predicate">The predicate at least one element must satisfy.</param>
    /// <param name="because">An optional diagnostic reason.</param>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="predicate" /> is <see langword="null" />.
    /// </exception>
    [AssertionMethod]
    public static void Any<TItem>(
        this Expectation<TItem[]> expectation,
        Func<TItem, bool> predicate,
        string? because = null)
    {
        CheckAny(expectation, expectation.Actual, predicate, because);
    }

    /// <summary>
    ///     Counts items in any non-generic enumerable without reflection.
    /// </summary>
    /// <param name="sequence">The sequence to count.</param>
    /// <returns>The element count.</returns>
    private static int CountItems(IEnumerable sequence)
    {
        if (sequence is ICollection collection)
        {
            return collection.Count;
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

    /// <summary>
    ///     Verifies that <paramref name="items" /> contains <paramref name="expectedItem" />.
    /// </summary>
    /// <typeparam name="TCollection">The expectation wrapper value type.</typeparam>
    /// <typeparam name="TItem">The element type.</typeparam>
    /// <param name="expectation">The expectation wrapper.</param>
    /// <param name="items">The observed sequence.</param>
    /// <param name="expectedItem">The expected element.</param>
    /// <param name="because">An optional diagnostic reason.</param>
    private static void CheckContains<TCollection, TItem>(
        Expectation<TCollection> expectation,
        IEnumerable<TItem>? items,
        TItem expectedItem,
        string? because)
    {
        if (items is null)
        {
            expectation.Fail(
                because ?? "Expected sequence to contain item, but sequence was null.",
                "<null>",
                Expectation<TItem>.FormatValue(expectedItem));
            return;
        }

        var comparer = EqualityComparer<TItem>.Default;
        foreach (var item in items)
        {
            if (comparer.Equals(item, expectedItem))
            {
                return;
            }
        }

        expectation.Fail(
            because ?? "Expected sequence to contain item.",
            FormatPreview(items),
            $"contains {Expectation<TItem>.FormatValue(expectedItem)}");
    }

    /// <summary>
    ///     Verifies that <paramref name="items" /> does not contain <paramref name="unexpectedItem" />.
    /// </summary>
    /// <typeparam name="TCollection">The expectation wrapper value type.</typeparam>
    /// <typeparam name="TItem">The element type.</typeparam>
    /// <param name="expectation">The expectation wrapper.</param>
    /// <param name="items">The observed sequence.</param>
    /// <param name="unexpectedItem">The disallowed element.</param>
    /// <param name="because">An optional diagnostic reason.</param>
    private static void CheckDoesNotContain<TCollection, TItem>(
        Expectation<TCollection> expectation,
        IEnumerable<TItem>? items,
        TItem unexpectedItem,
        string? because)
    {
        if (items is null)
        {
            return;
        }

        var comparer = EqualityComparer<TItem>.Default;
        foreach (var item in items)
        {
            if (comparer.Equals(item, unexpectedItem))
            {
                expectation.Fail(
                    because ?? "Expected sequence not to contain item.",
                    FormatPreview(items),
                    $"does not contain {Expectation<TItem>.FormatValue(unexpectedItem)}");
                return;
            }
        }
    }

    /// <summary>
    ///     Verifies that <paramref name="items" /> has exactly one element and returns it.
    /// </summary>
    /// <typeparam name="TCollection">The expectation wrapper value type.</typeparam>
    /// <typeparam name="TItem">The element type.</typeparam>
    /// <param name="expectation">The expectation wrapper.</param>
    /// <param name="items">The observed sequence.</param>
    /// <param name="because">An optional diagnostic reason.</param>
    /// <returns>The sole element.</returns>
    private static TItem CheckSingle<TCollection, TItem>(
        Expectation<TCollection> expectation,
        IEnumerable<TItem>? items,
        string? because)
    {
        if (items is null)
        {
            throw new AssertionException(new AssertionFailure
            {
                Expression = expectation.Expression,
                Message = because ?? "Expected a single element, but sequence was null.",
                Actual = "<null>",
                Expected = "count=1",
            });
        }

        var materialized = items as IReadOnlyList<TItem> ?? [.. items];
        if (materialized.Count != 1)
        {
            throw new AssertionException(new AssertionFailure
            {
                Expression = expectation.Expression,
                Message = because ?? "Expected sequence to contain a single element.",
                Actual = $"count={materialized.Count.ToString(CultureInfo.InvariantCulture)} {FormatPreview(materialized)}",
                Expected = "count=1",
            });
        }

        return materialized[0];
    }

    /// <summary>
    ///     Verifies element-by-element equality between <paramref name="actual" /> and <paramref name="expected" />.
    /// </summary>
    /// <typeparam name="TCollection">The expectation wrapper value type.</typeparam>
    /// <typeparam name="TItem">The element type.</typeparam>
    /// <param name="expectation">The expectation wrapper.</param>
    /// <param name="actual">The observed sequence.</param>
    /// <param name="expected">The expected sequence.</param>
    /// <param name="because">An optional diagnostic reason.</param>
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

        var actualList = actual as IReadOnlyList<TItem> ?? [.. actual];
        var expectedList = expected as IReadOnlyList<TItem> ?? [.. expected];
        var comparer = EqualityComparer<TItem>.Default;

        var min = Math.Min(actualList.Count, expectedList.Count);
        for (var i = 0; i < min; i++)
        {
            if (!comparer.Equals(actualList[i], expectedList[i]))
            {
                expectation.Fail(
                    because ?? $"Sequences differed at index {i.ToString(CultureInfo.InvariantCulture)}.",
                    Expectation<TItem>.FormatValue(actualList[i]),
                    Expectation<TItem>.FormatValue(expectedList[i]));
                return;
            }
        }

        if (actualList.Count != expectedList.Count)
        {
            expectation.Fail(
                because ?? "Expected sequences to have the same length.",
                $"count={actualList.Count.ToString(CultureInfo.InvariantCulture)} {FormatPreview(actualList)}",
                $"count={expectedList.Count.ToString(CultureInfo.InvariantCulture)} {FormatPreview(expectedList)}");
        }
    }

    /// <summary>
    ///     Verifies that every item satisfies <paramref name="predicate" />.
    /// </summary>
    /// <typeparam name="TCollection">The expectation wrapper value type.</typeparam>
    /// <typeparam name="TItem">The element type.</typeparam>
    /// <param name="expectation">The expectation wrapper.</param>
    /// <param name="items">The observed sequence.</param>
    /// <param name="predicate">The item predicate.</param>
    /// <param name="because">An optional diagnostic reason.</param>
    private static void CheckAll<TCollection, TItem>(
        Expectation<TCollection> expectation,
        IEnumerable<TItem>? items,
        Func<TItem, bool> predicate,
        string? because)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        if (items is null)
        {
            expectation.Fail(because ?? "Expected sequence to be non-null.", "<null>", "all match predicate");
            return;
        }

        var index = 0;
        foreach (var item in items)
        {
            if (!predicate(item))
            {
                expectation.Fail(
                    because ?? $"Element at index {index.ToString(CultureInfo.InvariantCulture)} did not satisfy predicate.",
                    Expectation<TItem>.FormatValue(item),
                    "predicate(item) == true");
                return;
            }

            index++;
        }
    }

    /// <summary>
    ///     Verifies that at least one item satisfies <paramref name="predicate" />.
    /// </summary>
    /// <typeparam name="TCollection">The expectation wrapper value type.</typeparam>
    /// <typeparam name="TItem">The element type.</typeparam>
    /// <param name="expectation">The expectation wrapper.</param>
    /// <param name="items">The observed sequence.</param>
    /// <param name="predicate">The item predicate.</param>
    /// <param name="because">An optional diagnostic reason.</param>
    private static void CheckAny<TCollection, TItem>(
        Expectation<TCollection> expectation,
        IEnumerable<TItem>? items,
        Func<TItem, bool> predicate,
        string? because)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        if (items is null)
        {
            expectation.Fail(because ?? "Expected at least one matching element, but sequence was null.", "<null>", "any match predicate");
            return;
        }

        foreach (var item in items)
        {
            if (predicate(item))
            {
                return;
            }
        }

        expectation.Fail(
            because ?? "Expected at least one element to satisfy predicate.",
            FormatPreview(items),
            "at least one matching element");
    }

    /// <summary>
    ///     Formats up to eight elements of a sequence for compact failure diagnostics.
    /// </summary>
    /// <typeparam name="TItem">The element type.</typeparam>
    /// <param name="items">The items to summarize.</param>
    /// <returns>A compact preview string.</returns>
    private static string FormatPreview<TItem>(IEnumerable<TItem> items)
    {
        var parts = new List<string>(9);
        var count = 0;
        foreach (var item in items)
        {
            if (count < 8)
            {
                parts.Add(Expectation<TItem>.FormatValue(item));
            }

            count++;
        }

        if (count > 8)
        {
            parts.Add($"... (+{(count - 8).ToString(CultureInfo.InvariantCulture)} more)");
        }

        return "[" + string.Join(", ", parts) + "]";
    }
}
