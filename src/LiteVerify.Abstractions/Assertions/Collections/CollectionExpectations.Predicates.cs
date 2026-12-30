using System.Globalization;

namespace LiteVerify.Abstractions.Assertions;

public static partial class CollectionExpectations
{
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

        var preview = new List<string>(9);
        var count = 0;
        foreach (var item in items)
        {
            if (predicate(item))
            {
                return;
            }

            if (count < 8)
            {
                preview.Add(Expectation<TItem>.FormatValue(item));
            }

            count++;
        }

        expectation.Fail(
            because ?? "Expected at least one element to satisfy predicate.",
            FormatCapturedPreview(preview, count),
            "at least one matching element");
    }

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

        return FormatCapturedPreview(parts, count);
    }

    private static string FormatCapturedPreview(List<string> parts, int count)
    {
        if (count > 8)
        {
            parts.Add($"... (+{(count - 8).ToString(CultureInfo.InvariantCulture)} more)");
        }

        return "[" + string.Join(", ", parts) + "]";
    }
}
