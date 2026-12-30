using System.Globalization;

namespace LiteVerify.Abstractions.Assertions;

public static partial class CollectionExpectations
{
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
    /// <remarks>
    ///     When called inside <see cref="Expect.All(Action{AssertionGroup})" />, a failed assertion records the
    ///     failure and immediately terminates the group while preserving any earlier failures recorded in that group.
    /// </remarks>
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
    /// <remarks>
    ///     When called inside <see cref="Expect.All(Action{AssertionGroup})" />, a failed assertion records the
    ///     failure and immediately terminates the group while preserving any earlier failures recorded in that group.
    /// </remarks>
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
    /// <remarks>
    ///     When called inside <see cref="Expect.All(Action{AssertionGroup})" />, a failed assertion records the
    ///     failure and immediately terminates the group while preserving any earlier failures recorded in that group.
    /// </remarks>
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
    /// <remarks>
    ///     When called inside <see cref="Expect.All(Action{AssertionGroup})" />, a failed assertion records the
    ///     failure and immediately terminates the group while preserving any earlier failures recorded in that group.
    /// </remarks>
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

        var preview = new List<string>(9);
        var count = 0;
        var comparer = EqualityComparer<TItem>.Default;
        foreach (var item in items)
        {
            if (comparer.Equals(item, expectedItem))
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
            because ?? "Expected sequence to contain item.",
            FormatCapturedPreview(preview, count),
            $"contains {Expectation<TItem>.FormatValue(expectedItem)}");
    }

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

        var preview = new List<string>(9);
        var count = 0;
        var found = false;
        var comparer = EqualityComparer<TItem>.Default;
        foreach (var item in items)
        {
            if (!found && comparer.Equals(item, unexpectedItem))
            {
                found = true;
            }

            if (count < 8)
            {
                preview.Add(Expectation<TItem>.FormatValue(item));
            }

            count++;
        }

        if (found)
        {
            expectation.Fail(
                because ?? "Expected sequence not to contain item.",
                FormatCapturedPreview(preview, count),
                $"does not contain {Expectation<TItem>.FormatValue(unexpectedItem)}");
        }
    }

    private static TItem CheckSingle<TCollection, TItem>(
        Expectation<TCollection> expectation,
        IEnumerable<TItem>? items,
        string? because)
    {
        if (items is null)
        {
            throw expectation.FailAndThrow(
                because ?? "Expected a single element, but sequence was null.",
                "<null>",
                "count=1");
        }

        if (items is IReadOnlyList<TItem> list)
        {
            if (list.Count != 1)
            {
                throw expectation.FailAndThrow(
                    because ?? "Expected sequence to contain a single element.",
                    $"count={list.Count.ToString(CultureInfo.InvariantCulture)} {FormatPreview(list)}",
                    "count=1");
            }

            return list[0];
        }

        using var enumerator = items.GetEnumerator();
        if (!enumerator.MoveNext())
        {
            throw expectation.FailAndThrow(
                because ?? "Expected sequence to contain a single element.",
                "count=0 []",
                "count=1");
        }

        var first = enumerator.Current;
        if (enumerator.MoveNext())
        {
            var preview = new List<string>(9)
            {
                Expectation<TItem>.FormatValue(first),
                Expectation<TItem>.FormatValue(enumerator.Current),
            };
            var count = 2;
            while (enumerator.MoveNext())
            {
                if (count < 8)
                {
                    preview.Add(Expectation<TItem>.FormatValue(enumerator.Current));
                }

                count++;
            }

            throw expectation.FailAndThrow(
                because ?? "Expected sequence to contain a single element.",
                $"count={count.ToString(CultureInfo.InvariantCulture)} {FormatCapturedPreview(preview, count)}",
                "count=1");
        }

        return first;
    }
}
