using System.Globalization;
using System.Text;

namespace LiteVerify.Snapshots;

/// <summary>
///     Formats bounded line-by-line diffs between expected and actual snapshot text using plain ASCII markers.
/// </summary>
internal static class UnifiedDiffFormatter
{
    /// <summary>
    ///     Maximum number of differing lines included in a formatted diff before truncation.
    /// </summary>
    private const int MaxDiffLines = 40;

    /// <summary>
    ///     Builds a readable diff between <paramref name="expected" /> and <paramref name="actual" />.
    /// </summary>
    /// <param name="expected">The stored snapshot content.</param>
    /// <param name="actual">The observed output content.</param>
    /// <returns>The formatted diff text.</returns>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="expected" /> or <paramref name="actual" /> is <see langword="null" />.
    /// </exception>
    public static string Format(string expected, string actual)
    {
        ArgumentNullException.ThrowIfNull(expected);
        ArgumentNullException.ThrowIfNull(actual);

        var expectedLines = expected.Split('\n');
        var actualLines = actual.Split('\n');
        var maxLineCount = Math.Max(expectedLines.Length, actualLines.Length);

        var builder = new StringBuilder();
        var emittedCount = 0;
        var omittedCount = 0;

        for (var index = 0; index < maxLineCount; index++)
        {
            var hasExpected = index < expectedLines.Length;
            var hasActual = index < actualLines.Length;

            if (hasExpected && hasActual && string.Equals(expectedLines[index], actualLines[index], StringComparison.Ordinal))
            {
                continue;
            }

            var lineNumber = index + 1;
            if (hasExpected)
            {
                AppendLine(builder, '-', lineNumber, expectedLines[index], ref emittedCount, ref omittedCount);
            }

            if (hasActual)
            {
                AppendLine(builder, '+', lineNumber, actualLines[index], ref emittedCount, ref omittedCount);
            }
        }

        if (omittedCount > 0)
        {
            builder.Append(CultureInfo.InvariantCulture, $"... ({omittedCount} more differing lines omitted)");
        }

        return builder.ToString().TrimEnd();
    }

    /// <summary>
    ///     Appends one formatted diff line when the output budget has not been reached.
    /// </summary>
    /// <param name="builder">The destination buffer.</param>
    /// <param name="marker">The ASCII marker (<c>-</c> for expected, <c>+</c> for actual).</param>
    /// <param name="lineNumber">The one-based line number.</param>
    /// <param name="content">The line text.</param>
    /// <param name="emittedCount">The count of emitted diff lines.</param>
    /// <param name="omittedCount">The count of omitted diff lines beyond <see cref="MaxDiffLines" />.</param>
    private static void AppendLine(
        StringBuilder builder,
        char marker,
        int lineNumber,
        string content,
        ref int emittedCount,
        ref int omittedCount)
    {
        if (emittedCount >= MaxDiffLines)
        {
            omittedCount++;
            return;
        }

        builder.Append(CultureInfo.InvariantCulture, $"{marker} {lineNumber}: {content}");
        builder.Append('\n');
        emittedCount++;
    }
}
