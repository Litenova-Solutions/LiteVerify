using System.ComponentModel;
using LiteVerify.Fixtures.Workspace.Directories;
using LiteVerify.Fixtures.Workspace.Processes;

namespace LiteVerify.Fixtures.Workspace.Git;

/// <summary>
///     Scoped handle to an attached git worktree that removes itself cleanly on disposal.
/// </summary>
public sealed class GitWorktreeLease : IAsyncDisposable
{
    /// <summary>
    ///     Path of the parent git repository that owns this worktree.
    /// </summary>
    private readonly string _repositoryPath;

    /// <summary>
    ///     Tracks whether disposal has already executed.
    /// </summary>
    private int _disposed;

    /// <summary>
    ///     Initializes a new instance of the <see cref="GitWorktreeLease" /> class.
    /// </summary>
    /// <param name="repositoryPath">The parent repository path.</param>
    /// <param name="branchName">The branch checked out in the worktree.</param>
    /// <param name="worktreePath">The worktree directory path.</param>
    internal GitWorktreeLease(string repositoryPath, string branchName, string worktreePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(repositoryPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(branchName);
        ArgumentException.ThrowIfNullOrWhiteSpace(worktreePath);

        _repositoryPath = repositoryPath;
        BranchName = branchName;
        WorktreePath = worktreePath;
    }

    /// <summary>
    ///     Name of the branch created for this worktree.
    /// </summary>
    public string BranchName { get; }

    /// <summary>
    ///     Absolute path to the worktree directory.
    /// </summary>
    public string WorktreePath { get; }

    /// <summary>
    ///     Executes a <c>git</c> command inside the worktree directory.
    /// </summary>
    /// <param name="arguments">Arguments passed directly to <c>git</c>.</param>
    /// <param name="cancellationToken">Cancels execution.</param>
    /// <returns>The captured process result.</returns>
    public ValueTask<ProcessResult> RunGitAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        return ProcessRunner.RunAsync("git", arguments, WorktreePath, cancellationToken: cancellationToken);
    }

    /// <summary>
    ///     Writes UTF-8 text (without a byte-order mark) to <paramref name="relativePath" /> inside the worktree.
    /// </summary>
    /// <param name="relativePath">The path relative to <see cref="WorktreePath" />.</param>
    /// <param name="content">The text content to write.</param>
    /// <returns>The full path of the written file.</returns>
    public string WriteFile(string relativePath, string content)
    {
        return WorkspaceDirectory.WriteTextFile(WorktreePath, relativePath, content);
    }

    /// <summary>
    ///     Reads UTF-8 text from <paramref name="relativePath" /> inside the worktree.
    /// </summary>
    /// <param name="relativePath">The path relative to <see cref="WorktreePath" />.</param>
    /// <returns>The file text content.</returns>
    public string ReadFile(string relativePath)
    {
        return WorkspaceDirectory.ReadTextFile(WorktreePath, relativePath);
    }

    /// <summary>
    ///     Detaches and deletes the worktree directory.
    /// </summary>
    /// <returns>A task representing cleanup completion.</returns>
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        if (Directory.Exists(_repositoryPath))
        {
            try
            {
                _ = await ProcessRunner.RunAsync(
                    "git",
                    ["worktree", "remove", "--force", WorktreePath],
                    _repositoryPath,
                    timeout: TimeSpan.FromSeconds(10)).ConfigureAwait(false);
            }
            catch (Win32Exception)
            {
                // Best-effort cleanup when git is no longer invocable.
            }
            catch (TimeoutException)
            {
                // Fall back to direct directory removal below.
            }
            catch (IOException)
            {
                // Fall back to direct directory removal below.
            }
            catch (InvalidOperationException)
            {
                // Fall back to direct directory removal below.
            }
        }

        WorkspaceDirectory.DeleteDirectoryWithRetry(WorktreePath);
        GC.SuppressFinalize(this);
    }
}
