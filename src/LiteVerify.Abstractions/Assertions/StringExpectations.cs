using System.Globalization;
using System.Text.RegularExpressions;

namespace LiteVerify.Abstractions.Assertions;

/// <summary>
///     Zero-reflection string and byte-sequence assertion extensions on <see cref="Expectation{TValue}" />.
/// </summary>
public static class StringExpectations
{
    /// <summary>
    ///     Asserts that the observed string starts with <paramref name="prefix" />.
    /// </summary>
    /// <param name="expectation">The string expectation.</param>
    /// <param name="prefix">The expected prefix.</param>
    /// <param name="comparison">The string comparison mode.</param>
    /// <param name="because">An optional diagnostic reason.</param>
    [AssertionMethod]
    public static void StartsWith(
        this Expectation<string?> expectation,
        string prefix,
        StringComparison comparison = StringComparison.Ordinal,
        string? because = null)
    {
        ArgumentNullException.ThrowIfNull(prefix);
        if (expectation.Actual is null || !expectation.Actual.StartsWith(prefix, comparison))
        {
            expectation.Fail(
                because ?? "Expected text to start with prefix.",
                Expectation<string?>.FormatValue(expectation.Actual),
                $"starts with \"{prefix}\"");
        }
    }

    /// <summary>
    ///     Asserts that the observed string ends with <paramref name="suffix" />.
    /// </summary>
    /// <param name="expectation">The string expectation.</param>
    /// <param name="suffix">The expected suffix.</param>
    /// <param name="comparison">The string comparison mode.</param>
    /// <param name="because">An optional diagnostic reason.</param>
    [AssertionMethod]
    public static void EndsWith(
        this Expectation<string?> expectation,
        string suffix,
        StringComparison comparison = StringComparison.Ordinal,
        string? because = null)
    {
        ArgumentNullException.ThrowIfNull(suffix);
        if (expectation.Actual is null || !expectation.Actual.EndsWith(suffix, comparison))
        {
            expectation.Fail(
                because ?? "Expected text to end with suffix.",
                Expectation<string?>.FormatValue(expectation.Actual),
                $"ends with \"{suffix}\"");
        }
    }

    /// <summary>
    ///     Asserts that the observed string does not contain <paramref name="substring" />.
    /// </summary>
    /// <param name="expectation">The string expectation.</param>
    /// <param name="substring">The disallowed substring.</param>
    /// <param name="comparison">The string comparison mode.</param>
    /// <param name="because">An optional diagnostic reason.</param>
    [AssertionMethod]
    public static void DoesNotContain(
        this Expectation<string?> expectation,
        string substring,
        StringComparison comparison = StringComparison.Ordinal,
        string? because = null)
    {
        ArgumentNullException.ThrowIfNull(substring);
        if (expectation.Actual is not null && expectation.Actual.Contains(substring, comparison))
        {
            expectation.Fail(
                because ?? "Expected text not to contain substring.",
                Expectation<string?>.FormatValue(expectation.Actual),
                $"does not contain \"{substring}\"");
        }
    }

    /// <summary>
    ///     Asserts that the observed string is <see langword="null" />, empty, or whitespace.
    /// </summary>
    /// <param name="expectation">The string expectation.</param>
    /// <param name="because">An optional diagnostic reason.</param>
    [AssertionMethod]
    public static void IsNullOrWhiteSpace(this Expectation<string?> expectation, string? because = null)
    {
        if (!string.IsNullOrWhiteSpace(expectation.Actual))
        {
            expectation.Fail(
                because ?? "Expected string to be null, empty, or whitespace.",
                Expectation<string?>.FormatValue(expectation.Actual),
                "<null or whitespace>");
        }
    }

    /// <summary>
    ///     Asserts that the observed string is neither <see langword="null" /> nor whitespace.
    /// </summary>
    /// <param name="expectation">The string expectation.</param>
    /// <param name="because">An optional diagnostic reason.</param>
    [AssertionMethod]
    public static void IsNotNullOrWhiteSpace(this Expectation<string?> expectation, string? because = null)
    {
        if (string.IsNullOrWhiteSpace(expectation.Actual))
        {
            expectation.Fail(
                because ?? "Expected non-empty text.",
                Expectation<string?>.FormatValue(expectation.Actual),
                "<non-whitespace string>");
        }
    }

    /// <summary>
    ///     Asserts that the observed string matches <paramref name="regex" />.
    /// </summary>
    /// <param name="expectation">The string expectation.</param>
    /// <param name="regex">The compiled or runtime regular expression.</param>
    /// <param name="because">An optional diagnostic reason.</param>
    [AssertionMethod]
    public static void Matches(this Expectation<string?> expectation, Regex regex, string? because = null)
    {
        ArgumentNullException.ThrowIfNull(regex);
        if (expectation.Actual is null || !regex.IsMatch(expectation.Actual))
        {
            expectation.Fail(
                because ?? "Expected text to match regular expression.",
                Expectation<string?>.FormatValue(expectation.Actual),
                $"matches /{regex}/");
        }
    }

    /// <summary>
    ///     Asserts that two byte arrays are byte-for-byte identical, reporting the first differing offset and hex bytes.
    /// </summary>
    /// <param name="expectation">The byte array expectation.</param>
    /// <param name="expected">The expected byte sequence.</param>
    /// <param name="because">An optional diagnostic reason.</param>
    [AssertionMethod]
    public static void BytesEqual(
        this Expectation<byte[]> expectation,
        ReadOnlySpan<byte> expected,
        string? because = null)
    {
        if (expectation.Actual is null)
        {
            expectation.Fail(
                because ?? "Expected byte sequence to match, but actual was null.",
                "<null>",
                $"length={expected.Length.ToString(CultureInfo.InvariantCulture)}");
            return;
        }

        var actual = expectation.Actual.AsSpan();
        var min = Math.Min(actual.Length, expected.Length);
        for (var i = 0; i < min; i++)
        {
            if (actual[i] != expected[i])
            {
                expectation.Fail(
                    because ?? $"Byte sequences differed at offset {i.ToString(CultureInfo.InvariantCulture)}.",
                    $"0x{actual[i]:X2} (len={actual.Length.ToString(CultureInfo.InvariantCulture)})",
                    $"0x{expected[i]:X2} (len={expected.Length.ToString(CultureInfo.InvariantCulture)})");
                return;
            }
        }

        if (actual.Length != expected.Length)
        {
            expectation.Fail(
                because ?? "Byte sequences differed in length.",
                $"length={actual.Length.ToString(CultureInfo.InvariantCulture)}",
                $"length={expected.Length.ToString(CultureInfo.InvariantCulture)}");
        }
    }
}
