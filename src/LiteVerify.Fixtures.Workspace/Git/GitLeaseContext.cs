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
    ///     Initializes a new instance of the <see cref="GitLeaseContext" /> class.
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
    /// <param name="cancellationToken">Cancels execution.</param>
    /// <returns>The captured process result.</returns>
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
    public string WriteFile(string relativePath, string content)
    {
        return WorkspaceDirectory.WriteTextFile(RootPath, relativePath, content);
    }

    /// <summary>
    ///     Reads UTF-8 text from <paramref name="relativePath" /> inside the leased repository.
    /// </summary>
    /// <param name="relativePath">The path relative to <see cref="RootPath" />.</param>
    /// <returns>The file text content.</returns>
    public string ReadFile(string relativePath)
    {
        return WorkspaceDirectory.ReadTextFile(RootPath, relativePath);
    }

    /// <summary>
    ///     Creates a new git worktree on a newly created branch <paramref name="branchName" /> outside the repository working tree.
    /// </summary>
    /// <param name="branchName">The new branch name to create and check out in the worktree.</param>
    /// <param name="cancellationToken">Cancels worktree creation.</param>
    /// <returns>A disposable <see cref="GitWorktreeLease" /> that removes the worktree on disposal.</returns>
    public async ValueTask<GitWorktreeLease> CreateWorktreeAsync(string branchName, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(branchName);

        var worktreePath = Path.Combine(_worktreeParentDirectory, $"wt_{Guid.NewGuid():N}");
        var result = await RunGitAsync(["worktree", "add", "-b", branchName, worktreePath], cancellationToken).ConfigureAwait(false);
        result.ExpectSuccess($"creating worktree for branch '{branchName}' should succeed");

        return new GitWorktreeLease(RootPath, branchName, worktreePath);
    }
}
