namespace LiteVerify.Fixtures.Containers.Naming;

/// <summary>
///     Generates short, collision-resistant lowercase ASCII identifiers for per-lease databases, queues, topics, and buckets.
/// </summary>
public static class LeaseIdentifier
{
    /// <summary>
    ///     Creates a unique identifier prefixed with a sanitized form of <paramref name="prefix" /> using
    ///     <paramref name="separator" /> and bounded to <paramref name="maxLength" /> characters.
    /// </summary>
    /// <param name="prefix">
    ///     Short prefix identifying the owner or resource kind; characters outside <c>[a-z0-9]</c> and
    ///     <paramref name="separator" /> after lowercasing are replaced with <paramref name="separator" /> and
    ///     collapsed, falling back to <c>lease</c> if empty after sanitization.
    /// </param>
    /// <param name="separator">Separator inserted between <paramref name="prefix" /> and the random suffix.</param>
    /// <param name="suffixLength">Number of lowercase hex characters appended (between 4 and 32).</param>
    /// <param name="maxLength">Maximum total length of the generated identifier.</param>
    /// <returns>A lowercase identifier safe for SQL, AMQP, Kafka, S3, and Azure blob naming constraints.</returns>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="prefix" /> is <see langword="null" />, empty, or whitespace.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     Thrown when <paramref name="suffixLength" /> or <paramref name="maxLength" /> is out of range.
    /// </exception>
    public static string Next(
        string prefix,
        char separator = '-',
        int suffixLength = 12,
        int maxLength = 63)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(prefix);
        ArgumentOutOfRangeException.ThrowIfLessThan(suffixLength, 4);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(suffixLength, 32);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxLength, suffixLength + 2);

        var normalizedPrefix = SanitizePrefix(prefix, separator);
        var suffix = Guid.NewGuid().ToString("N")[..suffixLength];
        var maxPrefixLength = maxLength - suffixLength - 1;
        if (normalizedPrefix.Length > maxPrefixLength)
        {
            normalizedPrefix = normalizedPrefix[..maxPrefixLength].TrimEnd('_', separator);
        }

        return $"{normalizedPrefix}{separator}{suffix}";
    }

    private static string SanitizePrefix(string prefix, char separator)
    {
        var replacement = separator is '-' or '_' or '.' ? separator : '_';
        var trimmed = prefix.Trim().ToLowerInvariant();
        var buffer = new char[trimmed.Length];
        var length = 0;
        var lastWasSeparator = true;

        foreach (var ch in trimmed)
        {
            var isAllowed = (ch is >= 'a' and <= 'z') || (ch is >= '0' and <= '9');
            if (isAllowed)
            {
                buffer[length++] = ch;
                lastWasSeparator = false;
            }
            else if (!lastWasSeparator)
            {
                buffer[length++] = replacement;
                lastWasSeparator = true;
            }
        }

        while (length > 0 && buffer[length - 1] == replacement)
        {
            length--;
        }

        return length == 0 ? "lease" : new string(buffer, 0, length);
    }
}
