using LiteVerify.Fixtures.Workspace.Directories;
using LiteVerify.Fixtures.Workspace.Processes;

namespace LiteVerify.Fixtures.Workspace.Git;

/// <summary>
///     Provides file and git command helpers for seeding a <see cref="GitRepoTemplate{TState}" /> once per session.
/// </summary>
public sealed class GitSeedContext
{
    /// <summary>
    ///     Initializes a new instance of the <see cref="GitSeedContext" /> class.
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
    /// <param name="cancellationToken">Cancels execution.</param>
    /// <returns>The captured process result.</returns>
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
    public string WriteFile(string relativePath, string content)
    {
        return WorkspaceDirectory.WriteTextFile(RootPath, relativePath, content);
    }

    /// <summary>
    ///     Stages all working tree changes and creates a commit with <paramref name="message" />.
    /// </summary>
    /// <param name="message">The commit message.</param>
    /// <param name="cancellationToken">Cancels execution.</param>
    /// <returns>The <see cref="ProcessResult" /> from <c>git commit</c>.</returns>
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
