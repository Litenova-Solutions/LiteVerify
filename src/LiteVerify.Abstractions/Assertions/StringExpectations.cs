using System.Text.RegularExpressions;

namespace LiteVerify.Abstractions.Assertions;

/// <summary>
///     Zero-reflection string assertion extensions on <see cref="Expectation{TValue}" />.
/// </summary>
public static class StringExpectations
{
    /// <summary>
    ///     Asserts that the observed string contains <paramref name="substring" />.
    /// </summary>
    /// <typeparam name="TString">The observed string type (<see cref="string" /> or nullable <see cref="string" />).</typeparam>
    /// <param name="expectation">The string expectation.</param>
    /// <param name="substring">The expected substring.</param>
    /// <param name="comparison">The string comparison mode.</param>
    /// <param name="because">An optional diagnostic reason.</param>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="substring" /> is <see langword="null" />.
    /// </exception>
    [AssertionMethod]
    public static void Contains<TString>(
        this Expectation<TString> expectation,
        string substring,
        StringComparison comparison = StringComparison.Ordinal,
        string? because = null)
        where TString : class?, IComparable<string>?, IEnumerable<char>?
    {
        ArgumentNullException.ThrowIfNull(substring);
        if (expectation.Actual is not string text || !text.Contains(substring, comparison))
        {
            expectation.Fail(
                because ?? "Expected text to contain substring.",
                FormatActual(expectation.Actual),
                $"contains \"{substring}\"");
        }
    }

    /// <summary>
    ///     Asserts that the observed string starts with <paramref name="prefix" />.
    /// </summary>
    /// <typeparam name="TString">The observed string type (<see cref="string" /> or nullable <see cref="string" />).</typeparam>
    /// <param name="expectation">The string expectation.</param>
    /// <param name="prefix">The expected prefix.</param>
    /// <param name="comparison">The string comparison mode.</param>
    /// <param name="because">An optional diagnostic reason.</param>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="prefix" /> is <see langword="null" />.
    /// </exception>
    [AssertionMethod]
    public static void StartsWith<TString>(
        this Expectation<TString> expectation,
        string prefix,
        StringComparison comparison = StringComparison.Ordinal,
        string? because = null)
        where TString : class?, IComparable<string>?, IEnumerable<char>?
    {
        ArgumentNullException.ThrowIfNull(prefix);
        if (expectation.Actual is not string text || !text.StartsWith(prefix, comparison))
        {
            expectation.Fail(
                because ?? "Expected text to start with prefix.",
                FormatActual(expectation.Actual),
                $"starts with \"{prefix}\"");
        }
    }

    /// <summary>
    ///     Asserts that the observed string ends with <paramref name="suffix" />.
    /// </summary>
    /// <typeparam name="TString">The observed string type (<see cref="string" /> or nullable <see cref="string" />).</typeparam>
    /// <param name="expectation">The string expectation.</param>
    /// <param name="suffix">The expected suffix.</param>
    /// <param name="comparison">The string comparison mode.</param>
    /// <param name="because">An optional diagnostic reason.</param>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="suffix" /> is <see langword="null" />.
    /// </exception>
    [AssertionMethod]
    public static void EndsWith<TString>(
        this Expectation<TString> expectation,
        string suffix,
        StringComparison comparison = StringComparison.Ordinal,
        string? because = null)
        where TString : class?, IComparable<string>?, IEnumerable<char>?
    {
        ArgumentNullException.ThrowIfNull(suffix);
        if (expectation.Actual is not string text || !text.EndsWith(suffix, comparison))
        {
            expectation.Fail(
                because ?? "Expected text to end with suffix.",
                FormatActual(expectation.Actual),
                $"ends with \"{suffix}\"");
        }
    }

    /// <summary>
    ///     Asserts that the observed string does not contain <paramref name="substring" />.
    /// </summary>
    /// <typeparam name="TString">The observed string type (<see cref="string" /> or nullable <see cref="string" />).</typeparam>
    /// <param name="expectation">The string expectation.</param>
    /// <param name="substring">The disallowed substring.</param>
    /// <param name="comparison">The string comparison mode.</param>
    /// <param name="because">An optional diagnostic reason.</param>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="substring" /> is <see langword="null" />.
    /// </exception>
    [AssertionMethod]
    public static void DoesNotContain<TString>(
        this Expectation<TString> expectation,
        string substring,
        StringComparison comparison = StringComparison.Ordinal,
        string? because = null)
        where TString : class?, IComparable<string>?, IEnumerable<char>?
    {
        ArgumentNullException.ThrowIfNull(substring);
        if (expectation.Actual is null)
        {
            expectation.Fail(
                because ?? "Expected text not to contain substring, but text was null.",
                "<null>",
                $"does not contain \"{substring}\"");
            return;
        }

        if (expectation.Actual is not string text)
        {
            expectation.Fail(
                because ?? "Expected a string value.",
                FormatActual(expectation.Actual),
                $"does not contain \"{substring}\"");
            return;
        }

        if (text.Contains(substring, comparison))
        {
            expectation.Fail(
                because ?? "Expected text not to contain substring.",
                text,
                $"does not contain \"{substring}\"");
        }
    }

    /// <summary>
    ///     Asserts that the observed string is <see langword="null" />, empty, or whitespace.
    /// </summary>
    /// <typeparam name="TString">The observed string type (<see cref="string" /> or nullable <see cref="string" />).</typeparam>
    /// <param name="expectation">The string expectation.</param>
    /// <param name="because">An optional diagnostic reason.</param>
    [AssertionMethod]
    public static void IsNullOrWhiteSpace<TString>(
        this Expectation<TString> expectation,
        string? because = null)
        where TString : class?, IComparable<string>?, IEnumerable<char>?
    {
        if (expectation.Actual is not null && expectation.Actual is not string)
        {
            expectation.Fail(
                because ?? "Expected string to be null, empty, or whitespace.",
                FormatActual(expectation.Actual),
                "<null or whitespace>");
            return;
        }

        var text = expectation.Actual as string;
        if (!string.IsNullOrWhiteSpace(text))
        {
            expectation.Fail(
                because ?? "Expected string to be null, empty, or whitespace.",
                FormatActual(text),
                "<null or whitespace>");
        }
    }

    /// <summary>
    ///     Asserts that the observed string is neither <see langword="null" /> nor whitespace.
    /// </summary>
    /// <typeparam name="TString">The observed string type (<see cref="string" /> or nullable <see cref="string" />).</typeparam>
    /// <param name="expectation">The string expectation.</param>
    /// <param name="because">An optional diagnostic reason.</param>
    [AssertionMethod]
    public static void IsNotNullOrWhiteSpace<TString>(
        this Expectation<TString> expectation,
        string? because = null)
        where TString : class?, IComparable<string>?, IEnumerable<char>?
    {
        if (expectation.Actual is not string text || string.IsNullOrWhiteSpace(text))
        {
            expectation.Fail(
                because ?? "Expected non-empty text.",
                FormatActual(expectation.Actual),
                "<non-whitespace string>");
        }
    }

    /// <summary>
    ///     Asserts that the observed string matches <paramref name="regex" />.
    /// </summary>
    /// <typeparam name="TString">The observed string type (<see cref="string" /> or nullable <see cref="string" />).</typeparam>
    /// <param name="expectation">The string expectation.</param>
    /// <param name="regex">The regular expression pattern.</param>
    /// <param name="because">An optional diagnostic reason.</param>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="regex" /> is <see langword="null" />.
    /// </exception>
    [AssertionMethod]
    public static void Matches<TString>(
        this Expectation<TString> expectation,
        Regex regex,
        string? because = null)
        where TString : class?, IComparable<string>?, IEnumerable<char>?
    {
        ArgumentNullException.ThrowIfNull(regex);
        if (expectation.Actual is not string text || !regex.IsMatch(text))
        {
            expectation.Fail(
                because ?? "Expected text to match regular expression.",
                FormatActual(expectation.Actual),
                $"matches /{regex}/");
        }
    }

    private static string FormatActual(object? value)
    {
        return value switch
        {
            null => "<null>",
            string text => text,
            _ => value.GetType().FullName ?? value.GetType().Name,
        };
    }
}
