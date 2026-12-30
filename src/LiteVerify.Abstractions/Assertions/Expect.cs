using System.Diagnostics.CodeAnalysis;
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
///     Expect.That(items.Count).IsEqualTo(3);
///
///     Expect.All(group =&gt;
///     {
///         group.That(user.Name).IsNotNullOrWhiteSpace();
///         group.That(user.Age).IsAtLeast(18);
///     });
///
///     var error = Expect.Throws&lt;InvalidOperationException&gt;(() =&gt; service.Start());
///     Expect.That(error.Message).Contains("already running");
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
    ///     Starts a sequence expectation over any <see cref="IEnumerable{T}" /> regardless of concrete collection type.
    /// </summary>
    /// <typeparam name="TItem">The sequence element type.</typeparam>
    /// <param name="actual">The observed sequence.</param>
    /// <param name="expression">The caller-captured C# expression.</param>
    /// <returns>An expectation typed over <see cref="IEnumerable{T}" />.</returns>
    public static Expectation<IEnumerable<TItem>> Sequence<TItem>(
        IEnumerable<TItem> actual,
        [CallerArgumentExpression(nameof(actual))] string expression = "")
    {
        return new Expectation<IEnumerable<TItem>>(actual, expression, null);
    }

    /// <summary>
    ///     Evaluates a group of expectations and reports every failure together.
    /// </summary>
    /// <param name="checks">The delegate performing grouped expectations.</param>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="checks" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="AssertionException">
    ///     Thrown when one or more expectations recorded in the group fail.
    /// </exception>
    [AssertionMethod]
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
    ///     Thrown when <paramref name="action" /> does not throw or throws a different exception type.
    /// </exception>
    [AssertionMethod]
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
    ///     Asserts that an asynchronous <see cref="Task" />-returning <paramref name="action" /> throws
    ///     <typeparamref name="TException" />.
    /// </summary>
    /// <typeparam name="TException">The expected exception type.</typeparam>
    /// <param name="action">The asynchronous delegate expected to throw.</param>
    /// <param name="expression">The caller-captured C# expression.</param>
    /// <returns>The thrown exception instance.</returns>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="action" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="AssertionException">
    ///     Thrown when <paramref name="action" /> does not throw or throws a different exception type.
    /// </exception>
    [AssertionMethod]
    [OverloadResolutionPriority(1)]
    public static async ValueTask<TException> ThrowsAsync<TException>(
        Func<Task> action,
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
    ///     Asserts that an asynchronous <see cref="ValueTask" />-returning <paramref name="action" /> throws
    ///     <typeparamref name="TException" />.
    /// </summary>
    /// <typeparam name="TException">The expected exception type.</typeparam>
    /// <param name="action">The asynchronous delegate expected to throw.</param>
    /// <param name="expression">The caller-captured C# expression.</param>
    /// <returns>The thrown exception instance.</returns>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="action" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="AssertionException">
    ///     Thrown when <paramref name="action" /> does not throw or throws a different exception type.
    /// </exception>
    [AssertionMethod]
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
    ///     Asserts that <paramref name="action" /> completes without throwing an exception.
    /// </summary>
    /// <param name="action">The delegate expected to succeed.</param>
    /// <param name="expression">The caller-captured C# expression.</param>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="action" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="AssertionException">
    ///     Thrown when <paramref name="action" /> throws any exception.
    /// </exception>
    [AssertionMethod]
    public static void DoesNotThrow(
        Action action,
        [CallerArgumentExpression(nameof(action))] string expression = "")
    {
        ArgumentNullException.ThrowIfNull(action);

        try
        {
            action();
        }
        catch (Exception actual)
        {
            throw new AssertionException(new AssertionFailure
            {
                Expression = expression,
                Message = $"Expected no exception, but {actual.GetType().Name} was thrown: {actual.Message}",
                Actual = actual.GetType().FullName,
                Expected = "<no exception>",
            });
        }
    }

    /// <summary>
    ///     Asserts that an asynchronous <see cref="Task" />-returning <paramref name="action" /> completes without throwing.
    /// </summary>
    /// <param name="action">The asynchronous delegate expected to succeed.</param>
    /// <param name="expression">The caller-captured C# expression.</param>
    /// <returns>Completes once <paramref name="action" /> finishes without throwing.</returns>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="action" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="AssertionException">
    ///     Thrown when <paramref name="action" /> throws any exception.
    /// </exception>
    [AssertionMethod]
    [OverloadResolutionPriority(1)]
    public static async ValueTask DoesNotThrowAsync(
        Func<Task> action,
        [CallerArgumentExpression(nameof(action))] string expression = "")
    {
        ArgumentNullException.ThrowIfNull(action);

        try
        {
            await action().ConfigureAwait(false);
        }
        catch (Exception actual)
        {
            throw new AssertionException(new AssertionFailure
            {
                Expression = expression,
                Message = $"Expected no exception, but {actual.GetType().Name} was thrown: {actual.Message}",
                Actual = actual.GetType().FullName,
                Expected = "<no exception>",
            });
        }
    }

    /// <summary>
    ///     Asserts that an asynchronous <see cref="ValueTask" />-returning <paramref name="action" /> completes without throwing.
    /// </summary>
    /// <param name="action">The asynchronous delegate expected to succeed.</param>
    /// <param name="expression">The caller-captured C# expression.</param>
    /// <returns>Completes once <paramref name="action" /> finishes without throwing.</returns>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="action" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="AssertionException">
    ///     Thrown when <paramref name="action" /> throws any exception.
    /// </exception>
    [AssertionMethod]
    public static async ValueTask DoesNotThrowAsync(
        Func<ValueTask> action,
        [CallerArgumentExpression(nameof(action))] string expression = "")
    {
        ArgumentNullException.ThrowIfNull(action);

        try
        {
            await action().ConfigureAwait(false);
        }
        catch (Exception actual)
        {
            throw new AssertionException(new AssertionFailure
            {
                Expression = expression,
                Message = $"Expected no exception, but {actual.GetType().Name} was thrown: {actual.Message}",
                Actual = actual.GetType().FullName,
                Expected = "<no exception>",
            });
        }
    }

    /// <summary>
    ///     Drains an <see cref="IAsyncEnumerable{T}" /> into an immutable list for sequence assertions.
    /// </summary>
    /// <typeparam name="TItem">The streamed item type.</typeparam>
    /// <param name="stream">The async stream to enumerate.</param>
    /// <param name="cancellationToken">Stops enumeration when canceled; already-collected items are discarded.</param>
    /// <returns>All enumerated items in order.</returns>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="stream" /> is <see langword="null" />.
    /// </exception>
    public static async ValueTask<IReadOnlyList<TItem>> CollectAsync<TItem>(
        IAsyncEnumerable<TItem> stream,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        var items = new List<TItem>();
        await foreach (var item in stream.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            items.Add(item);
        }

        return items;
    }

    /// <summary>
    ///     Asserts that an <see cref="IAsyncEnumerable{T}" /> yields exactly <paramref name="expected" /> in order.
    /// </summary>
    /// <typeparam name="TItem">The streamed item type.</typeparam>
    /// <param name="stream">The async stream to verify.</param>
    /// <param name="expected">The expected ordered elements.</param>
    /// <param name="because">Optional diagnostic reason.</param>
    /// <param name="cancellationToken">Stops enumeration when canceled before sequence comparison runs.</param>
    /// <returns>Completes once the stream finishes and matches <paramref name="expected" />.</returns>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="stream" /> or <paramref name="expected" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="AssertionException">
    ///     Thrown when the enumerated items differ from <paramref name="expected" /> in length, value, or order.
    /// </exception>
    [AssertionMethod]
    public static async ValueTask StreamEqualsAsync<TItem>(
        IAsyncEnumerable<TItem> stream,
        IReadOnlyList<TItem> expected,
        string? because = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(expected);
        var actual = await CollectAsync(stream, cancellationToken).ConfigureAwait(false);
        new Expectation<IReadOnlyList<TItem>>(actual, "Expect.StreamEqualsAsync", null).SequenceEqual(expected, because);
    }

    /// <summary>
    ///     Fails immediately with an explicit diagnostic message.
    /// </summary>
    /// <param name="message">The non-empty failure explanation.</param>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="message" /> is <see langword="null" />, empty, or whitespace.
    /// </exception>
    /// <exception cref="AssertionException">
    ///     Always thrown with <paramref name="message" /> when validation passes.
    /// </exception>
    [AssertionMethod]
    [DoesNotReturn]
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
