using LiteVerify.Abstractions.Assertions;

namespace LiteVerify.Fixtures.Workspace.Processes;

/// <summary>
///     Captures exit status, standard streams, elapsed duration, and formatted command line from a completed process.
/// </summary>
public sealed class ProcessResult
{
    /// <summary>
    ///     Exit code returned by the process.
    /// </summary>
    public required int ExitCode { get; init; }

    /// <summary>
    ///     Full captured standard output text.
    /// </summary>
    public required string StandardOutput { get; init; }

    /// <summary>
    ///     Full captured standard error text.
    /// </summary>
    public required string StandardError { get; init; }

    /// <summary>
    ///     Elapsed wall-clock duration of the process execution.
    /// </summary>
    public required TimeSpan Duration { get; init; }

    /// <summary>
    ///     Formatted command line string for diagnostic reporting.
    /// </summary>
    public required string CommandLine { get; init; }

    /// <summary>
    ///     Whether the process exited with code <c>0</c>.
    /// </summary>
    public bool Succeeded => ExitCode == 0;

    /// <summary>
    ///     Asserts that the process exited with code <c>0</c>, throwing <see cref="AssertionException" /> with full output diagnostics otherwise.
    /// </summary>
    /// <param name="because">Optional reason explaining why the command was expected to succeed.</param>
    /// <exception cref="AssertionException">Thrown when <see cref="ExitCode" /> is non-zero.</exception>
    [AssertionMethod]
    public void ExpectSuccess(string? because = null)
    {
        if (Succeeded)
        {
            return;
        }

        var reasonPrefix = string.IsNullOrWhiteSpace(because)
            ? $"Process exited with non-zero code {ExitCode}."
            : $"Process exited with non-zero code {ExitCode} because {because}.";

        var message = $"{reasonPrefix}{Environment.NewLine}" +
                      $"Command: {CommandLine}{Environment.NewLine}" +
                      $"StandardOutput:{Environment.NewLine}{StandardOutput}{Environment.NewLine}" +
                      $"StandardError:{Environment.NewLine}{StandardError}";

        throw new AssertionException(new AssertionFailure
        {
            Expression = CommandLine,
            Message = message,
            Expected = "exit code 0",
            Actual = $"exit code {ExitCode}",
        });
    }
}
