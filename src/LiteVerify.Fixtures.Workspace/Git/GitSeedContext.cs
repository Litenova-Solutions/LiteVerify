using LiteVerify.Fixtures.Workspace.Directories;
using LiteVerify.Fixtures.Workspace.Processes;

namespace LiteVerify.Fixtures.Workspace.Git;

/// <summary>
///     Provides file and git command helpers for seeding a <see cref="GitRepoTemplate{TState}" /> once per session.
/// </summary>
public sealed class GitSeedContext
{
    /// <summary>
    ///     Creates a seed context bound to the template git repository directory.
    /// </summary>
    /// <param name="rootPath">The absolute path of the template git repository.</param>
    internal GitSeedContext(string rootPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootPath);
        RootPath = rootPath;
    }

    /// <summary>
    ///     Absolute path to the template git repository directory.
    /// </summary>
    public string RootPath { get; }

    /// <summary>
    ///     Executes a <c>git</c> command inside the template repository.
    /// </summary>
    /// <param name="arguments">Arguments passed directly to <c>git</c>.</param>
    /// <param name="cancellationToken">Token that cancels the git process and terminates its process tree.</param>
    /// <returns>The captured process result.</returns>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="arguments" /> is <see langword="null" />.
    /// </exception>
    public ValueTask<ProcessResult> RunGitAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        return ProcessRunner.RunAsync("git", arguments, RootPath, cancellationToken: cancellationToken);
    }

    /// <summary>
    ///     Writes UTF-8 text (without a byte-order mark) to <paramref name="relativePath" /> inside the template repository.
    /// </summary>
    /// <param name="relativePath">The path relative to <see cref="RootPath" />.</param>
    /// <param name="content">The text content to write.</param>
    /// <returns>The full path of the written file.</returns>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="relativePath" /> is empty or consists only of whitespace.
    /// </exception>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="relativePath" /> or <paramref name="content" /> is <see langword="null" />.
    /// </exception>
    public string WriteFile(string relativePath, string content)
    {
        return WorkspaceDirectory.WriteTextFile(RootPath, relativePath, content);
    }

    /// <summary>
    ///     Stages all working tree changes and creates a commit with <paramref name="message" />.
    /// </summary>
    /// <param name="message">The commit message.</param>
    /// <param name="cancellationToken">Token that cancels staging or committing and terminates the git process tree.</param>
    /// <returns>The <see cref="ProcessResult" /> from <c>git commit</c>.</returns>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="message" /> is empty or consists only of whitespace.
    /// </exception>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="message" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="LiteVerify.Abstractions.Assertions.AssertionException">
    ///     Thrown when <c>git add</c> or <c>git commit</c> exits with a non-zero code.
    /// </exception>
    public async ValueTask<ProcessResult> CommitAllAsync(string message, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(message);

        var addResult = await RunGitAsync(["add", "-A"], cancellationToken).ConfigureAwait(false);
        addResult.ExpectSuccess("staging template repository changes should succeed");

        var commitResult = await RunGitAsync(["commit", "-m", message], cancellationToken).ConfigureAwait(false);
        commitResult.ExpectSuccess("committing template repository changes should succeed");
        return commitResult;
    }
}
