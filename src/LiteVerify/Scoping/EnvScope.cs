namespace LiteVerify.Scoping;

/// <summary>
///     Sets one or more process environment variables for the duration of a scope and restores their original
///     values in reverse order when disposed.
/// </summary>
/// <remarks>
///     Environment variables are process-global state. Do not run tests that mutate the same variable
///     concurrently; guard them with <see cref="LiteVerify.Abstractions.Attributes.ExclusiveAttribute" />.
///     <see cref="Dispose" /> is idempotent and rolls back partial mutations if <see cref="SetMany" /> fails
///     midway through validation.
/// </remarks>
public sealed class EnvScope : IDisposable
{
    /// <summary>
    ///     Captured original environment variable entries restored on disposal.
    /// </summary>
    private readonly (string Name, string? OriginalValue)[] _originals;

    /// <summary>
    ///     Tracks whether this scope has already been disposed.
    /// </summary>
    private int _disposed;

    /// <summary>
    ///     Captures the original environment variable entries to restore on disposal.
    /// </summary>
    /// <param name="originals">Original environment variable values captured before mutation.</param>
    private EnvScope((string Name, string? OriginalValue)[] originals)
    {
        _originals = originals;
    }

    /// <summary>
    ///     Sets environment variable <paramref name="name" /> to <paramref name="value" /> and returns a scope
    ///     that restores the prior value on disposal.
    /// </summary>
    /// <param name="name">The environment variable name.</param>
    /// <param name="value">The value to assign, or <see langword="null" /> to unset the variable.</param>
    /// <returns>A disposable scope restoring the original value.</returns>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="name" /> is <see langword="null" />, empty, or whitespace.
    /// </exception>
    public static EnvScope Set(string name, string? value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var original = Environment.GetEnvironmentVariable(name);
        Environment.SetEnvironmentVariable(name, value);
        return new EnvScope([(name, original)]);
    }

    /// <summary>
    ///     Sets all environment variables in <paramref name="values" /> and returns a scope that restores each
    ///     prior value in reverse order on disposal.
    /// </summary>
    /// <param name="values">Map of variable names to assigned values (<see langword="null" /> unsets a variable).</param>
    /// <returns>A disposable scope restoring all original values.</returns>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="values" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="ArgumentException">
    ///     Thrown when any key in <paramref name="values" /> is <see langword="null" />, empty, or whitespace.
    /// </exception>
    public static EnvScope SetMany(IReadOnlyDictionary<string, string?> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        var originals = new List<(string Name, string? OriginalValue)>(values.Count);

        try
        {
            foreach (var pair in values)
            {
                ArgumentException.ThrowIfNullOrWhiteSpace(pair.Key);
                var original = Environment.GetEnvironmentVariable(pair.Key);
                originals.Add((pair.Key, original));
                Environment.SetEnvironmentVariable(pair.Key, pair.Value);
            }
        }
        catch
        {
            for (var i = originals.Count - 1; i >= 0; i--)
            {
                Environment.SetEnvironmentVariable(originals[i].Name, originals[i].OriginalValue);
            }

            throw;
        }

        return new EnvScope([.. originals]);
    }

    /// <summary>
    ///     Restores all captured environment variables in reverse order.
    /// </summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        for (var i = _originals.Length - 1; i >= 0; i--)
        {
            Environment.SetEnvironmentVariable(_originals[i].Name, _originals[i].OriginalValue);
        }
    }
}
