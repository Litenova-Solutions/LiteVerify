using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.Json;

namespace LiteVerify.Abstractions.Assertions;

/// <summary>
///     Zero-allocation expectation wrapper over an observed value and its captured caller expression.
/// </summary>
/// <remarks>
///     When created through <see cref="Expect.That{TValue}(TValue, string)" />, a failed check immediately throws
///     <see cref="AssertionException" />. When created through <see cref="AssertionGroup.That{TValue}(TValue, string)" />,
///     failures accumulate until <see cref="Expect.All(Action{AssertionGroup})" /> finishes.
/// </remarks>
/// <typeparam name="TValue">The type of the observed value.</typeparam>
public readonly ref struct Expectation<TValue>
{
    /// <summary>
    ///     The observed value.
    /// </summary>
    private readonly TValue _actual;

    /// <summary>
    ///     The captured C# source expression.
    /// </summary>
    private readonly string _expression;

    /// <summary>
    ///     The optional grouping scope collecting multiple failures.
    /// </summary>
    private readonly AssertionGroup? _group;

    /// <summary>
    ///     Creates an expectation wrapper around <paramref name="actual" /> and its captured expression.
    /// </summary>
    /// <param name="actual">The observed value.</param>
    /// <param name="expression">The captured caller expression.</param>
    /// <param name="group">The optional grouping scope.</param>
    internal Expectation(TValue actual, string expression, AssertionGroup? group)
    {
        _actual = actual;
        _expression = expression;
        _group = group;
    }

    /// <summary>
    ///     Observed value held by this expectation.
    /// </summary>
    internal TValue Actual => _actual;

    /// <summary>
    ///     Captured caller expression text.
    /// </summary>
    internal string Expression => _expression;

    /// <summary>
    ///     Asserts that the observed value equals <paramref name="expected" />.
    /// </summary>
    /// <param name="expected">The expected value.</param>
    /// <param name="because">An optional diagnostic reason.</param>
    [AssertionMethod]
    public void IsEqualTo(TValue expected, string? because = null)
    {
        if (!EqualityComparer<TValue>.Default.Equals(_actual, expected))
        {
            Fail(because ?? "Expected values to be equal.", FormatValue(_actual), FormatValue(expected));
        }
    }

    /// <summary>
    ///     Asserts that the observed value equals <paramref name="expected" /> using <paramref name="comparer" />.
    /// </summary>
    /// <param name="expected">The expected value.</param>
    /// <param name="comparer">The equality comparer.</param>
    /// <param name="because">An optional diagnostic reason.</param>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="comparer" /> is <see langword="null" />.
    /// </exception>
    [AssertionMethod]
    public void IsEqualTo(TValue expected, IEqualityComparer<TValue> comparer, string? because = null)
    {
        ArgumentNullException.ThrowIfNull(comparer);
        if (!comparer.Equals(_actual, expected))
        {
            Fail(because ?? "Expected values to be equal.", FormatValue(_actual), FormatValue(expected));
        }
    }

    /// <summary>
    ///     Asserts that the observed value does not equal <paramref name="unexpected" />.
    /// </summary>
    /// <param name="unexpected">The disallowed value.</param>
    /// <param name="because">An optional diagnostic reason.</param>
    [AssertionMethod]
    public void IsNotEqualTo(TValue unexpected, string? because = null)
    {
        if (EqualityComparer<TValue>.Default.Equals(_actual, unexpected))
        {
            Fail(because ?? "Expected values to differ.", FormatValue(_actual), $"not {FormatValue(unexpected)}");
        }
    }

    /// <summary>
    ///     Asserts that the observed reference is identical to <paramref name="expected" />.
    /// </summary>
    /// <param name="expected">The expected object instance.</param>
    /// <param name="because">An optional diagnostic reason.</param>
    [AssertionMethod]
    public void IsSameAs(object? expected, string? because = null)
    {
        if (!ReferenceEquals(_actual, expected))
        {
            Fail(because ?? "Expected identical object reference.", FormatValue(_actual), FormatObject(expected));
        }
    }

    /// <summary>
    ///     Asserts that the observed reference is not identical to <paramref name="unexpected" />.
    /// </summary>
    /// <param name="unexpected">The disallowed object instance.</param>
    /// <param name="because">An optional diagnostic reason.</param>
    [AssertionMethod]
    public void IsNotSameAs(object? unexpected, string? because = null)
    {
        if (ReferenceEquals(_actual, unexpected))
        {
            Fail(because ?? "Expected distinct object references.", FormatValue(_actual), "distinct instance");
        }
    }

    /// <summary>
    ///     Asserts that the observed value is <see langword="null" />.
    /// </summary>
    /// <param name="because">An optional diagnostic reason.</param>
    [AssertionMethod]
    public void IsNull(string? because = null)
    {
        if (_actual is not null)
        {
            Fail(because ?? "Expected null.", FormatValue(_actual), "<null>");
        }
    }

    /// <summary>
    ///     Asserts that the observed value is not <see langword="null" />.
    /// </summary>
    /// <param name="because">An optional diagnostic reason.</param>
    [AssertionMethod]
    public void IsNotNull(string? because = null)
    {
        if (_actual is null)
        {
            Fail(because ?? "Expected a non-null value.", "<null>", "<not null>");
        }
    }

    /// <summary>
    ///     Asserts that the observed value has exact runtime type <typeparamref name="TExpected" /> and returns it.
    /// </summary>
    /// <remarks>
    ///     When called inside <see cref="Expect.All(Action{AssertionGroup})" />, a failed type assertion records the
    ///     failure and immediately terminates the group while preserving any earlier failures recorded in that group.
    /// </remarks>
    /// <typeparam name="TExpected">The expected exact runtime type.</typeparam>
    /// <param name="because">An optional diagnostic reason.</param>
    /// <returns>The observed value typed as <typeparamref name="TExpected" />.</returns>
    /// <exception cref="AssertionException">
    ///     Thrown when the observed value is <see langword="null" /> or does not have exact runtime type
    ///     <typeparamref name="TExpected" />.
    /// </exception>
    [AssertionMethod]
    public TExpected IsTypeOf<TExpected>(string? because = null)
    {
        if (_actual is TExpected matched && _actual.GetType() == typeof(TExpected))
        {
            return matched;
        }

        var actualType = _actual is null ? "<null>" : _actual.GetType().FullName;
        throw FailAndThrow(because ?? "Expected exact runtime type.", actualType, typeof(TExpected).FullName);
    }

    /// <summary>
    ///     Asserts that the observed value is assignable to <typeparamref name="TExpected" /> and returns it.
    /// </summary>
    /// <remarks>
    ///     When called inside <see cref="Expect.All(Action{AssertionGroup})" />, a failed type assertion records the
    ///     failure and immediately terminates the group while preserving any earlier failures recorded in that group.
    /// </remarks>
    /// <typeparam name="TExpected">The expected assignable type.</typeparam>
    /// <param name="because">An optional diagnostic reason.</param>
    /// <returns>The observed value typed as <typeparamref name="TExpected" />.</returns>
    /// <exception cref="AssertionException">
    ///     Thrown when the observed value is <see langword="null" /> or is not assignable to
    ///     <typeparamref name="TExpected" />.
    /// </exception>
    [AssertionMethod]
    public TExpected IsAssignableTo<TExpected>(string? because = null)
    {
        if (_actual is TExpected matched)
        {
            return matched;
        }

        var actualType = _actual is null ? "<null>" : _actual.GetType().FullName;
        throw FailAndThrow(because ?? "Expected value to be assignable to target type.", actualType, typeof(TExpected).FullName);
    }

    /// <summary>
    ///     Asserts that the observed value satisfies <paramref name="predicate" />.
    /// </summary>
    /// <param name="predicate">The predicate that must return <see langword="true" />.</param>
    /// <param name="because">An optional diagnostic reason.</param>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="predicate" /> is <see langword="null" />.
    /// </exception>
    [AssertionMethod]
    public void Satisfies(Func<TValue, bool> predicate, string? because = null)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        if (!predicate(_actual))
        {
            Fail(because ?? "Expected value to satisfy predicate.", FormatValue(_actual), null);
        }
    }

    /// <summary>
    ///     Asserts that a boolean observed value is <see langword="true" />.
    /// </summary>
    /// <param name="because">An optional diagnostic reason.</param>
    [AssertionMethod]
    public void IsTrue(string? because = null)
    {
        if (_actual is not bool flag || !flag)
        {
            Fail(because ?? "Expected true.", FormatValue(_actual), "True");
        }
    }

    /// <summary>
    ///     Asserts that a boolean observed value is <see langword="false" />.
    /// </summary>
    /// <param name="because">An optional diagnostic reason.</param>
    [AssertionMethod]
    public void IsFalse(string? because = null)
    {
        if (_actual is not bool flag || flag)
        {
            Fail(because ?? "Expected false.", FormatValue(_actual), "False");
        }
    }

    /// <summary>
    ///     Asserts that a comparable observed value is strictly greater than <paramref name="bound" />.
    /// </summary>
    /// <param name="bound">The exclusive lower bound.</param>
    /// <param name="because">An optional diagnostic reason.</param>
    [AssertionMethod]
    public void IsGreaterThan(TValue bound, string? because = null)
    {
        if (IsNaN(_actual) || IsNaN(bound) || Comparer<TValue>.Default.Compare(_actual, bound) <= 0)
        {
            Fail(because ?? "Expected value to be greater than bound.", FormatValue(_actual), $"> {FormatValue(bound)}");
        }
    }

    /// <summary>
    ///     Asserts that a comparable observed value is greater than or equal to <paramref name="bound" />.
    /// </summary>
    /// <param name="bound">The inclusive lower bound.</param>
    /// <param name="because">An optional diagnostic reason.</param>
    [AssertionMethod]
    public void IsAtLeast(TValue bound, string? because = null)
    {
        if (IsNaN(_actual) || IsNaN(bound) || Comparer<TValue>.Default.Compare(_actual, bound) < 0)
        {
            Fail(because ?? "Expected value to be at least bound.", FormatValue(_actual), $">= {FormatValue(bound)}");
        }
    }

    /// <summary>
    ///     Asserts that a comparable observed value is strictly less than <paramref name="bound" />.
    /// </summary>
    /// <param name="bound">The exclusive upper bound.</param>
    /// <param name="because">An optional diagnostic reason.</param>
    [AssertionMethod]
    public void IsLessThan(TValue bound, string? because = null)
    {
        if (IsNaN(_actual) || IsNaN(bound) || Comparer<TValue>.Default.Compare(_actual, bound) >= 0)
        {
            Fail(because ?? "Expected value to be less than bound.", FormatValue(_actual), $"< {FormatValue(bound)}");
        }
    }

    /// <summary>
    ///     Asserts that a comparable observed value is less than or equal to <paramref name="bound" />.
    /// </summary>
    /// <param name="bound">The inclusive upper bound.</param>
    /// <param name="because">An optional diagnostic reason.</param>
    [AssertionMethod]
    public void IsAtMost(TValue bound, string? because = null)
    {
        if (IsNaN(_actual) || IsNaN(bound) || Comparer<TValue>.Default.Compare(_actual, bound) > 0)
        {
            Fail(because ?? "Expected value to be at most bound.", FormatValue(_actual), $"<= {FormatValue(bound)}");
        }
    }

    /// <summary>
    ///     Asserts that a byte array observed value is byte-for-byte identical to <paramref name="expected" />.
    /// </summary>
    /// <param name="expected">The expected byte sequence.</param>
    /// <param name="because">An optional diagnostic reason.</param>
    [AssertionMethod]
    public void BytesEqual(ReadOnlySpan<byte> expected, string? because = null)
    {
        if (_actual is not byte[] bytes)
        {
            Fail(
                because ?? "Expected byte sequence to match.",
                FormatValue(_actual),
                $"length={expected.Length.ToString(CultureInfo.InvariantCulture)}");
            return;
        }

        var actual = bytes.AsSpan();
        if (actual.SequenceEqual(expected))
        {
            return;
        }

        var diffIndex = actual.CommonPrefixLength(expected);
        if (diffIndex < actual.Length && diffIndex < expected.Length)
        {
            Fail(
                because ?? $"Byte sequences differed at offset {diffIndex.ToString(CultureInfo.InvariantCulture)}.",
                $"0x{actual[diffIndex]:X2} (len={actual.Length.ToString(CultureInfo.InvariantCulture)})",
                $"0x{expected[diffIndex]:X2} (len={expected.Length.ToString(CultureInfo.InvariantCulture)})");
            return;
        }

        Fail(
            because ?? "Byte sequences differed in length.",
            $"length={actual.Length.ToString(CultureInfo.InvariantCulture)}",
            $"length={expected.Length.ToString(CultureInfo.InvariantCulture)}");
    }

    /// <summary>
    ///     Asserts that a JSON text or <see cref="JsonElement" /> observed value is semantically equal to
    ///     <paramref name="expectedJson" />, ignoring whitespace and object property ordering.
    /// </summary>
    /// <param name="expectedJson">The expected JSON document text.</param>
    /// <param name="because">An optional diagnostic reason.</param>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="expectedJson" /> is <see langword="null" />, empty, or whitespace.
    /// </exception>
    [AssertionMethod]
    public void JsonEquals(string expectedJson, string? because = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(expectedJson);
        JsonDocument expectedDoc;
        try
        {
            expectedDoc = JsonDocument.Parse(expectedJson);
        }
        catch (JsonException ex)
        {
            Fail(because ?? $"Expected valid JSON text: {ex.Message}", FormatValue(_actual), expectedJson);
            return;
        }

        using (expectedDoc)
        {
            if (_actual is JsonElement actualElement)
            {
                if (!JsonElement.DeepEquals(actualElement, expectedDoc.RootElement))
                {
                    Fail(
                        because ?? "Expected JSON documents to be semantically equal.",
                        actualElement.GetRawText(),
                        expectedDoc.RootElement.GetRawText());
                }

                return;
            }

            if (_actual is not string actualText || string.IsNullOrWhiteSpace(actualText))
            {
                Fail(because ?? "Expected valid JSON text.", FormatValue(_actual), expectedJson);
                return;
            }

            JsonDocument actualDoc;
            try
            {
                actualDoc = JsonDocument.Parse(actualText);
            }
            catch (JsonException ex)
            {
                Fail(because ?? $"Expected valid JSON text: {ex.Message}", actualText, expectedJson);
                return;
            }

            using (actualDoc)
            {
                if (!JsonElement.DeepEquals(actualDoc.RootElement, expectedDoc.RootElement))
                {
                    Fail(
                        because ?? "Expected JSON documents to be semantically equal.",
                        actualDoc.RootElement.GetRawText(),
                        expectedDoc.RootElement.GetRawText());
                }
            }
        }
    }

    /// <summary>
    ///     Records or throws an assertion failure.
    /// </summary>
    /// <param name="message">The diagnostic message.</param>
    /// <param name="actual">The formatted actual value.</param>
    /// <param name="expected">The formatted expected value.</param>
    internal void Fail(string message, string? actual, string? expected)
    {
        var failure = new AssertionFailure
        {
            Expression = _expression,
            Message = message,
            Actual = actual,
            Expected = expected,
        };

        if (_group is not null)
        {
            _group.Record(failure);
            return;
        }

        throw new AssertionException(failure);
    }

    /// <summary>
    ///     Records a failure and throws immediately, preserving any prior failures in an active
    ///     <see cref="AssertionGroup" />.
    /// </summary>
    /// <param name="message">The diagnostic message.</param>
    /// <param name="actual">The formatted actual value.</param>
    /// <param name="expected">The formatted expected value.</param>
    [DoesNotReturn]
    internal AssertionException FailAndThrow(string message, string? actual, string? expected)
    {
        var failure = new AssertionFailure
        {
            Expression = _expression,
            Message = message,
            Actual = actual,
            Expected = expected,
        };

        if (_group is not null)
        {
            _group.Record(failure);
            _group.ThrowIfFailed();
        }

        throw new AssertionException(failure);
    }

    private static bool IsNaN(TValue value)
    {
        return (value is double d && double.IsNaN(d)) || (value is float f && float.IsNaN(f));
    }

    /// <summary>
    ///     Formats a typed value safely using invariant culture.
    /// </summary>
    /// <param name="value">The value to format.</param>
    /// <returns>The formatted representation.</returns>
    internal static string FormatValue(TValue? value)
    {
        return FormatObject(value);
    }

    /// <summary>
    ///     Formats any object value safely using invariant culture.
    /// </summary>
    /// <param name="value">The object to format.</param>
    /// <returns>The formatted representation.</returns>
    internal static string FormatObject(object? value)
    {
        if (value is null)
        {
            return "<null>";
        }

        if (value is IFormattable formattable)
        {
            return formattable.ToString(null, CultureInfo.InvariantCulture);
        }

        return value.ToString() ?? string.Empty;
    }
}
