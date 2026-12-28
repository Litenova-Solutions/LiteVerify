using System.Runtime.CompilerServices;

namespace LiteVerify.Abstractions.Assertions;

/// <summary>
///     Static entry point for zero-allocation caller-argument expectations.
/// </summary>
/// <remarks>
///     Every assertion captures the C# expression text of the observed value via
///     <see cref="CallerArgumentExpressionAttribute" /> and throws <see cref="AssertionException" /> on failure
///     unless evaluated inside <see cref="All(Action{AssertionGroup})" />.
/// </remarks>
/// <example>
///     <code>
/// Expect.That(totalCents).IsEqualTo(1250L);
/// Expect.All(all =>
/// {
///     all.That(subtotal).IsAtLeast(0L);
///     all.That(total).IsEqualTo(subtotal + tax);
/// });
///     </code>
/// </example>
public static class Expect
{
    /// <summary>
    ///     Starts an expectation over <paramref name="actual" />.
    /// </summary>
    /// <typeparam name="TValue">The type of the observed value.</typeparam>
    /// <param name="actual">The observed value.</param>
    /// <param name="expression">The caller-captured C# expression.</param>
    /// <returns>An expectation over <paramref name="actual" />.</returns>
    public static Expectation<TValue> That<TValue>(
        TValue actual,
        [CallerArgumentExpression(nameof(actual))] string expression = "")
    {
        return new Expectation<TValue>(actual, expression, null);
    }

    /// <summary>
    ///     Evaluates a group of expectations and reports every failure together.
    /// </summary>
    /// <remarks>
    ///     Failures recorded through the supplied <see cref="AssertionGroup" /> are collected and thrown together
    ///     in a single <see cref="AssertionException" /> when <paramref name="checks" /> returns.
    /// </remarks>
    /// <param name="checks">The delegate performing grouped expectations.</param>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="checks" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="AssertionException">
    ///     Thrown when one or more expectations recorded in the group fail.
    /// </exception>
    public static void All(Action<AssertionGroup> checks)
    {
        ArgumentNullException.ThrowIfNull(checks);
        var group = new AssertionGroup();
        checks(group);
        group.ThrowIfFailed();
    }

    /// <summary>
    ///     Asserts that <paramref name="action" /> throws an exception of type <typeparamref name="TException" />.
    /// </summary>
    /// <typeparam name="TException">The expected exception type.</typeparam>
    /// <param name="action">The delegate expected to throw.</param>
    /// <param name="expression">The caller-captured C# expression.</param>
    /// <returns>The thrown exception instance.</returns>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="action" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="AssertionException">
    ///     Thrown when <paramref name="action" /> completes without throwing or throws an incompatible exception type.
    /// </exception>
    public static TException Throws<TException>(
        Action action,
        [CallerArgumentExpression(nameof(action))] string expression = "")
        where TException : Exception
    {
        ArgumentNullException.ThrowIfNull(action);

        try
        {
            action();
        }
        catch (TException expected)
        {
            return expected;
        }
        catch (Exception actual)
        {
            throw new AssertionException(new AssertionFailure
            {
                Expression = expression,
                Message = "Expected a different exception type.",
                Actual = actual.GetType().FullName,
                Expected = typeof(TException).FullName,
            });
        }

        throw new AssertionException(new AssertionFailure
        {
            Expression = expression,
            Message = "Expected an exception to be thrown.",
            Actual = "<none>",
            Expected = typeof(TException).FullName,
        });
    }

    /// <summary>
    ///     Asserts that an asynchronous <paramref name="action" /> throws <typeparamref name="TException" />.
    /// </summary>
    /// <typeparam name="TException">The expected exception type.</typeparam>
    /// <param name="action">The asynchronous delegate expected to throw.</param>
    /// <param name="expression">The caller-captured C# expression.</param>
    /// <returns>The thrown exception instance.</returns>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="action" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="AssertionException">
    ///     Thrown when <paramref name="action" /> completes without throwing or throws an incompatible exception type.
    /// </exception>
    public static async ValueTask<TException> ThrowsAsync<TException>(
        Func<ValueTask> action,
        [CallerArgumentExpression(nameof(action))] string expression = "")
        where TException : Exception
    {
        ArgumentNullException.ThrowIfNull(action);

        try
        {
            await action().ConfigureAwait(false);
        }
        catch (TException expected)
        {
            return expected;
        }
        catch (Exception actual)
        {
            throw new AssertionException(new AssertionFailure
            {
                Expression = expression,
                Message = "Expected a different exception type.",
                Actual = actual.GetType().FullName,
                Expected = typeof(TException).FullName,
            });
        }

        throw new AssertionException(new AssertionFailure
        {
            Expression = expression,
            Message = "Expected an exception to be thrown.",
            Actual = "<none>",
            Expected = typeof(TException).FullName,
        });
    }

    /// <summary>
    ///     Fails immediately with an explicit diagnostic message.
    /// </summary>
    /// <param name="message">The non-empty failure explanation.</param>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="message" /> is <see langword="null" />, empty, or whitespace.
    /// </exception>
    /// <exception cref="AssertionException">
    ///     Always thrown with <paramref name="message" />.
    /// </exception>
    public static void Fail(string message)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        throw new AssertionException(new AssertionFailure
        {
            Expression = "Expect.Fail",
            Message = message,
        });
    }
}
