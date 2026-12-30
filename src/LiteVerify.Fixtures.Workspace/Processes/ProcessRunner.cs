using System.Diagnostics;

namespace LiteVerify.Fixtures.Workspace.Processes;

/// <summary>
///     Runs external processes without shell interpolation while concurrently capturing standard output and error.
/// </summary>
public static class ProcessRunner
{
    /// <summary>
    ///     Executes <paramref name="fileName" /> with <paramref name="arguments" /> via <see cref="ProcessStartInfo.ArgumentList" />.
    /// </summary>
    /// <param name="fileName">The executable path or command name.</param>
    /// <param name="arguments">The argument list passed verbatim to the child process.</param>
    /// <param name="workingDirectory">Optional working directory for the child process.</param>
    /// <param name="environment">Optional environment overrides; a <see langword="null" /> value removes the variable.</param>
    /// <param name="timeout">Optional execution timeout; kills the entire process tree when exceeded.</param>
    /// <param name="cancellationToken">Cancels execution and kills the entire process tree when triggered.</param>
    /// <returns>The captured <see cref="ProcessResult" />.</returns>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="fileName" /> is empty or consists only of whitespace.
    /// </exception>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="fileName" /> or <paramref name="arguments" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     Thrown when <paramref name="timeout" /> is zero or negative and not <see cref="Timeout.InfiniteTimeSpan" />.
    /// </exception>
    /// <exception cref="TimeoutException">Thrown when <paramref name="timeout" /> elapses before the process exits.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken" /> is canceled.</exception>
    public static async ValueTask<ProcessResult> RunAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        string? workingDirectory = null,
        IReadOnlyDictionary<string, string?>? environment = null,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        ArgumentNullException.ThrowIfNull(arguments);

        if (timeout.HasValue && timeout.Value != Timeout.InfiniteTimeSpan && timeout.Value <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(timeout), timeout.Value, "Timeout must be positive or Timeout.InfiniteTimeSpan.");
        }

        var startInfo = new ProcessStartInfo
        {
            FileName = fileName,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };

        if (!string.IsNullOrWhiteSpace(workingDirectory))
        {
            startInfo.WorkingDirectory = workingDirectory;
        }

        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        if (environment is not null)
        {
            foreach (var pair in environment)
            {
                if (pair.Value is null)
                {
                    startInfo.Environment.Remove(pair.Key);
                }
                else
                {
                    startInfo.Environment[pair.Key] = pair.Value;
                }
            }
        }

        var commandLine = FormatCommandLine(fileName, arguments);
        using var process = new Process { StartInfo = startInfo };
        var hasTimeout = timeout.HasValue && timeout.Value != Timeout.InfiniteTimeSpan;
        using var timeoutCts = hasTimeout ? new CancellationTokenSource() : null;
        using var linkedCts = timeoutCts is not null
            ? CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutCts.Token)
            : null;

        var effectiveToken = linkedCts?.Token ?? cancellationToken;
        var startTimestamp = Stopwatch.GetTimestamp();

        process.Start();

        if (timeoutCts is not null && timeout.HasValue)
        {
            timeoutCts.CancelAfter(timeout.Value);
        }

        var stdoutTask = process.StandardOutput.ReadToEndAsync(effectiveToken);
        var stderrTask = process.StandardError.ReadToEndAsync(effectiveToken);

        try
        {
            await process.WaitForExitAsync(effectiveToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested && timeoutCts?.IsCancellationRequested == true)
        {
            TryKillProcessTree(process);
            await WaitForExitAfterKillAsync(process).ConfigureAwait(false);
            await DrainStreamSilentlyAsync(stdoutTask).ConfigureAwait(false);
            await DrainStreamSilentlyAsync(stderrTask).ConfigureAwait(false);
            throw new TimeoutException($"Process '{commandLine}' timed out after {timeout}.");
        }
        catch (OperationCanceledException)
        {
            TryKillProcessTree(process);
            await WaitForExitAfterKillAsync(process).ConfigureAwait(false);
            await DrainStreamSilentlyAsync(stdoutTask).ConfigureAwait(false);
            await DrainStreamSilentlyAsync(stderrTask).ConfigureAwait(false);
            throw;
        }

        var standardOutput = await stdoutTask.ConfigureAwait(false);
        var standardError = await stderrTask.ConfigureAwait(false);
        var duration = Stopwatch.GetElapsedTime(startTimestamp);

        return new ProcessResult
        {
            ExitCode = process.ExitCode,
            StandardOutput = standardOutput,
            StandardError = standardError,
            Duration = duration,
            CommandLine = commandLine,
        };
    }

    /// <summary>
    ///     Attempts to terminate <paramref name="process" /> and all descendant processes.
    /// </summary>
    /// <param name="process">The process to terminate.</param>
    private static void TryKillProcessTree(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch (InvalidOperationException)
        {
            // Process already exited before termination.
        }
        catch (NotSupportedException)
        {
            // Platform does not support process tree termination.
        }
    }

    /// <summary>
    ///     Waits briefly for a terminated process to exit so redirected pipes and child file handles are released.
    /// </summary>
    /// <param name="process">The terminated process handle.</param>
    /// <returns>Completes when the process exits or the 2-second grace period elapses.</returns>
    private static async ValueTask WaitForExitAfterKillAsync(Process process)
    {
        using var waitCts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        try
        {
            await process.WaitForExitAsync(waitCts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Process did not exit within the bounded grace period.
        }
        catch (InvalidOperationException)
        {
            // Process already exited or was never started.
        }
    }

    /// <summary>
    ///     Observes completion or cancellation of a redirected stream task without throwing.
    /// </summary>
    /// <param name="streamTask">The stream read task to drain.</param>
    /// <returns>A task that completes once the stream read finishes or cancels.</returns>
    private static async ValueTask DrainStreamSilentlyAsync(Task<string> streamTask)
    {
        try
        {
            _ = await streamTask.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Expected after cancellation or timeout.
        }
        catch (IOException)
        {
            // Stream closed during forced termination.
        }
    }

    /// <summary>
    ///     Formats <paramref name="fileName" /> and <paramref name="arguments" /> into a readable diagnostic command line.
    /// </summary>
    /// <param name="fileName">The executable name.</param>
    /// <param name="arguments">The argument list.</param>
    /// <returns>The formatted command line string.</returns>
    private static string FormatCommandLine(string fileName, IReadOnlyList<string> arguments)
    {
        if (arguments.Count == 0)
        {
            return QuoteIfNeeded(fileName);
        }

        var parts = new string[arguments.Count + 1];
        parts[0] = QuoteIfNeeded(fileName);
        for (var i = 0; i < arguments.Count; i++)
        {
            parts[i + 1] = QuoteIfNeeded(arguments[i]);
        }

        return string.Join(' ', parts);
    }

    /// <summary>
    ///     Wraps <paramref name="value" /> in double quotes when it contains whitespace, quotes, or is empty.
    /// </summary>
    /// <param name="value">The raw argument text.</param>
    /// <returns>The quoted or unmodified text for diagnostics.</returns>
    private static string QuoteIfNeeded(string value)
    {
        if (value.Length == 0)
        {
            return "\"\"";
        }

        var needsQuotes = false;
        foreach (var ch in value)
        {
            if (char.IsWhiteSpace(ch) || ch == '"')
            {
                needsQuotes = true;
                break;
            }
        }

        if (!needsQuotes)
        {
            return value;
        }

        return $"\"{value.Replace("\"", "\\\"", StringComparison.Ordinal)}\"";
    }
}
