using LiteVerify.Abstractions.Fixtures;
using LiteVerify.Fixtures.Workspace.Directories;
using LiteVerify.Fixtures.Workspace.Processes;

namespace LiteVerify.Fixtures.Workspace.Git;

/// <summary>
///     Describes a leased git repository directory, its isolation mode, and helpers for files, git commands, and worktrees.
/// </summary>
public sealed class GitLeaseContext
{
    /// <summary>
    ///     Parent directory where linked worktrees are created so they do not pollute the repository working tree.
    /// </summary>
    private readonly string _worktreeParentDirectory;

    /// <summary>
    ///     Creates a lease context bound to a repository directory and worktree parent path.
    /// </summary>
    /// <param name="rootPath">The leased repository root path.</param>
    /// <param name="isolation">The isolation mode backing this lease.</param>
    /// <param name="worktreeParentDirectory">The parent directory for linked worktrees.</param>
    internal GitLeaseContext(string rootPath, IsolationMode isolation, string worktreeParentDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(worktreeParentDirectory);

        RootPath = rootPath;
        Isolation = isolation;
        _worktreeParentDirectory = worktreeParentDirectory;
    }

    /// <summary>
    ///     Absolute path to the leased repository root directory.
    /// </summary>
    public string RootPath { get; }

    /// <summary>
    ///     Isolation mode backing this lease.
    /// </summary>
    public IsolationMode Isolation { get; }

    /// <summary>
    ///     Executes a <c>git</c> command inside the leased repository directory.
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
    ///     Writes UTF-8 text (without a byte-order mark) to <paramref name="relativePath" /> inside the leased repository.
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
    ///     Reads UTF-8 text from <paramref name="relativePath" /> inside the leased repository.
    /// </summary>
    /// <param name="relativePath">The path relative to <see cref="RootPath" />.</param>
    /// <returns>The file text content.</returns>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="relativePath" /> is empty or consists only of whitespace.
    /// </exception>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="relativePath" /> is <see langword="null" />.
    /// </exception>
    public string ReadFile(string relativePath)
    {
        return WorkspaceDirectory.ReadTextFile(RootPath, relativePath);
    }

    /// <summary>
    ///     Creates a new git worktree on a newly created branch <paramref name="branchName" /> outside the repository working tree.
    /// </summary>
    /// <param name="branchName">The new branch name to create and check out in the worktree.</param>
    /// <param name="cancellationToken">Token that cancels worktree creation and terminates the git process tree.</param>
    /// <returns>A disposable <see cref="GitWorktreeLease" /> that removes the worktree on disposal.</returns>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="branchName" /> is empty or consists only of whitespace.
    /// </exception>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="branchName" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="LiteVerify.Abstractions.Assertions.AssertionException">
    ///     Thrown when <c>git worktree add</c> exits with a non-zero code.
    /// </exception>
    public async ValueTask<GitWorktreeLease> CreateWorktreeAsync(string branchName, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(branchName);

        var worktreePath = Path.Combine(_worktreeParentDirectory, $"wt_{Guid.NewGuid():N}");
        var result = await RunGitAsync(["worktree", "add", "-b", branchName, worktreePath], cancellationToken).ConfigureAwait(false);
        result.ExpectSuccess($"creating worktree for branch '{branchName}' should succeed");

        return new GitWorktreeLease(RootPath, branchName, worktreePath);
    }
}
