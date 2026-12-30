using System.ComponentModel;
using LiteVerify.Abstractions.Fixtures;
using LiteVerify.Fixtures.Workspace.Directories;
using LiteVerify.Fixtures.Workspace.Processes;

namespace LiteVerify.Fixtures.Workspace.Git;

/// <summary>
///     Pre-baked git repository fixture initialized and seeded once per session, then leased to tests either directly
///     via <see cref="IsolationMode.ReadOnly" /> or as isolated recursive file copies preserving <c>.git</c>.
/// </summary>
/// <remarks>
///     Override <see cref="SeedTemplateAsync" /> to create baseline files and commits once per session, and override
///     <see cref="CreateLeaseStateAsync" /> to construct the typed state exposed inside each test's
///     <see cref="FixtureLease{TState}" />. Temporary session and clone directories are removed automatically on disposal.
/// </remarks>
/// <typeparam name="TState">The typed test state exposed inside each <see cref="FixtureLease{TState}" />.</typeparam>
public abstract class GitRepoTemplate<TState> : ITestFixture<TState>, IFixtureAvailability
{
    /// <summary>
    ///     Template configuration options.
    /// </summary>
    private readonly GitTemplateOptions _options;

    /// <summary>
    ///     Tracks created clone directories for cleanup on disposal.
    /// </summary>
    private readonly List<string> _trackedDirectories = [];

    /// <summary>
    ///     Synchronizes tracking of cloned repository directories.
    /// </summary>
    private readonly Lock _sync = new();

    /// <summary>
    ///     Session directory holding the template repository, clones, and worktrees.
    /// </summary>
    private WorkspaceDirectory? _sessionDirectory;

    /// <summary>
    ///     Path to the seeded template git repository.
    /// </summary>
    private string? _templatePath;

    /// <summary>
    ///     Tracks whether disposal has already executed.
    /// </summary>
    private int _disposed;

    /// <summary>
    ///     Configures a new git repository template with the specified options or defaults.
    /// </summary>
    /// <param name="options">Optional git template configuration options.</param>
    protected GitRepoTemplate(GitTemplateOptions? options = null)
    {
        _options = options ?? new GitTemplateOptions();
    }

    /// <inheritdoc />
    public async ValueTask<FixtureAvailability> CheckAvailabilityAsync(CancellationToken cancellationToken)
    {
        try
        {
            var result = await ProcessRunner.RunAsync(
                "git",
                ["--version"],
                timeout: TimeSpan.FromSeconds(5),
                cancellationToken: cancellationToken).ConfigureAwait(false);

            return result.Succeeded
                ? FixtureAvailability.Available
                : FixtureAvailability.Unavailable("git executable is not available.");
        }
        catch (Win32Exception)
        {
            return FixtureAvailability.Unavailable("git executable is not available.");
        }
        catch (TimeoutException)
        {
            return FixtureAvailability.Unavailable("git executable is not available.");
        }
        catch (FileNotFoundException)
        {
            return FixtureAvailability.Unavailable("git executable is not available.");
        }
    }

    /// <inheritdoc />
    /// <exception cref="ObjectDisposedException">
    ///     Thrown when this template has already been disposed.
    /// </exception>
    public async ValueTask InitializeAsync(CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed != 0, this);

        var sessionDirectory = WorkspaceDirectory.Create("lv_git", _options.RootDirectory);
        var templatePath = Path.Combine(sessionDirectory.RootPath, "template");
        Directory.CreateDirectory(templatePath);

        try
        {
            var seedContext = new GitSeedContext(templatePath);

            var initResult = await seedContext.RunGitAsync(["init", "-b", _options.DefaultBranch], cancellationToken).ConfigureAwait(false);
            initResult.ExpectSuccess("initializing template git repository should succeed");

            var nameResult = await seedContext.RunGitAsync(["config", "user.name", _options.UserName], cancellationToken).ConfigureAwait(false);
            nameResult.ExpectSuccess("configuring template git user.name should succeed");

            var emailResult = await seedContext.RunGitAsync(["config", "user.email", _options.UserEmail], cancellationToken).ConfigureAwait(false);
            emailResult.ExpectSuccess("configuring template git user.email should succeed");

            var autocrlfResult = await seedContext.RunGitAsync(["config", "core.autocrlf", "false"], cancellationToken).ConfigureAwait(false);
            autocrlfResult.ExpectSuccess("configuring template git core.autocrlf should succeed");

            await SeedTemplateAsync(seedContext, cancellationToken).ConfigureAwait(false);

            _sessionDirectory = sessionDirectory;
            _templatePath = templatePath;
        }
        catch
        {
            sessionDirectory.Dispose();
            throw;
        }
    }

    /// <inheritdoc />
    /// <exception cref="ObjectDisposedException">
    ///     Thrown when this template has already been disposed.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     Thrown when <see cref="InitializeAsync" /> has not completed before leasing.
    /// </exception>
    public async ValueTask<FixtureLease<TState>> LeaseAsync(IsolationMode isolation, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed != 0, this);

        var templatePath = _templatePath
            ?? throw new InvalidOperationException("GitRepoTemplate has not been initialized.");
        var sessionDirectory = _sessionDirectory
            ?? throw new InvalidOperationException("GitRepoTemplate has not been initialized.");

        if (isolation == IsolationMode.ReadOnly)
        {
            var readOnlyContext = new GitLeaseContext(templatePath, IsolationMode.ReadOnly, sessionDirectory.RootPath);
            var readOnlyState = await CreateLeaseStateAsync(readOnlyContext, cancellationToken).ConfigureAwait(false);
            return new FixtureLease<TState>(readOnlyState, IsolationMode.ReadOnly, static () => ValueTask.CompletedTask);
        }

        var clonePath = Path.Combine(sessionDirectory.RootPath, $"clone_{Guid.NewGuid():N}");
        CopyDirectory(templatePath, clonePath);

        lock (_sync)
        {
            _trackedDirectories.Add(clonePath);
        }

        try
        {
            var leaseContext = new GitLeaseContext(clonePath, isolation, sessionDirectory.RootPath);
            var state = await CreateLeaseStateAsync(leaseContext, cancellationToken).ConfigureAwait(false);

            return new FixtureLease<TState>(
                state,
                isolation,
                () =>
                {
                    RemoveTrackedDirectory(clonePath);
                    return ValueTask.CompletedTask;
                });
        }
        catch
        {
            RemoveTrackedDirectory(clonePath);
            throw;
        }
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return ValueTask.CompletedTask;
        }

        string[] directories;
        lock (_sync)
        {
            directories = [.. _trackedDirectories];
            _trackedDirectories.Clear();
        }

        foreach (var directory in directories)
        {
            WorkspaceDirectory.DeleteDirectoryWithRetry(directory);
        }

        _templatePath = null;

        if (_sessionDirectory is not null)
        {
            _sessionDirectory.Dispose();
            _sessionDirectory = null;
        }

        GC.SuppressFinalize(this);
        return ValueTask.CompletedTask;
    }

    /// <summary>
    ///     Populates baseline files and commits once on the template repository.
    /// </summary>
    /// <param name="context">The template seed context.</param>
    /// <param name="cancellationToken">Token observed while seeding files and commits.</param>
    /// <returns>Completes once baseline commits are written to the template repository.</returns>
    protected abstract ValueTask SeedTemplateAsync(GitSeedContext context, CancellationToken cancellationToken);

    /// <summary>
    ///     Creates the typed test state bound to a leased repository directory.
    /// </summary>
    /// <param name="context">The lease context describing the repository path and isolation mode.</param>
    /// <param name="cancellationToken">Token observed while constructing the lease state.</param>
    /// <returns>The typed state instance exposed to the test.</returns>
    protected abstract ValueTask<TState> CreateLeaseStateAsync(GitLeaseContext context, CancellationToken cancellationToken);

    /// <summary>
    ///     Removes a clone directory from tracking and deletes it with retries.
    /// </summary>
    /// <param name="directory">The clone directory path to remove.</param>
    private void RemoveTrackedDirectory(string directory)
    {
        lock (_sync)
        {
            _trackedDirectories.Remove(directory);
        }

        WorkspaceDirectory.DeleteDirectoryWithRetry(directory);
    }

    /// <summary>
    ///     Recursively copies <paramref name="sourceDirectory" /> to <paramref name="destinationDirectory" />, preserving all subdirectories and files including <c>.git</c>.
    /// </summary>
    /// <param name="sourceDirectory">The source directory root.</param>
    /// <param name="destinationDirectory">The destination directory root.</param>
    private static void CopyDirectory(string sourceDirectory, string destinationDirectory)
    {
        Directory.CreateDirectory(destinationDirectory);

        var options = new EnumerationOptions
        {
            RecurseSubdirectories = false,
            AttributesToSkip = 0,
            IgnoreInaccessible = false,
        };

        foreach (var file in Directory.EnumerateFiles(sourceDirectory, "*", options))
        {
            var destinationFile = Path.Combine(destinationDirectory, Path.GetFileName(file));
            File.Copy(file, destinationFile, overwrite: true);
        }

        foreach (var subDirectory in Directory.EnumerateDirectories(sourceDirectory, "*", options))
        {
            var destinationSubDirectory = Path.Combine(destinationDirectory, Path.GetFileName(subDirectory));
            CopyDirectory(subDirectory, destinationSubDirectory);
        }
    }
}
