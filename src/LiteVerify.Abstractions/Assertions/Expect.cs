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
    /// <returns>A task representing completion.</returns>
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
    /// <returns>A task representing completion.</returns>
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
    /// <param name="cancellationToken">Cancels enumeration.</param>
    /// <returns>All enumerated items in order.</returns>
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
    /// <param name="cancellationToken">Cancels enumeration.</param>
    /// <returns>A task representing assertion completion.</returns>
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
    [AssertionMethod]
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
