namespace LiteVerify.Fixtures.Containers.Naming;

/// <summary>
///     Generates short, collision-resistant lowercase ASCII identifiers for per-lease databases, queues, topics, and buckets.
/// </summary>
public static class LeaseIdentifier
{
    /// <summary>
    ///     Creates a unique identifier prefixed with <paramref name="prefix" /> using <paramref name="separator" />
    ///     and bounded to <paramref name="maxLength" /> characters.
    /// </summary>
    /// <param name="prefix">Short alphanumeric prefix identifying the owner or resource kind.</param>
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

        var normalizedPrefix = prefix.Trim().ToLowerInvariant();
        var suffix = Guid.NewGuid().ToString("N")[..suffixLength];
        var maxPrefixLength = maxLength - suffixLength - 1;
        if (normalizedPrefix.Length > maxPrefixLength)
        {
            normalizedPrefix = normalizedPrefix[..maxPrefixLength].TrimEnd(separator);
        }

        return $"{normalizedPrefix}{separator}{suffix}";
    }
}
