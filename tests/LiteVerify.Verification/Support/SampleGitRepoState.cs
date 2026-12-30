using LiteVerify.Fixtures.Workspace.Git;

namespace LiteVerify.Verification.Support;

/// <summary>
///     Typed lease state exposed by <see cref="SampleGitRepoTemplate" />.
/// </summary>
public sealed class SampleGitRepoState
{
    /// <summary>
    ///     Initializes a new instance of the <see cref="SampleGitRepoState" /> class.
    /// </summary>
    /// <param name="context">The leased git repository context.</param>
    public SampleGitRepoState(GitLeaseContext context)
    {
        Context = context ?? throw new ArgumentNullException(nameof(context));
    }

    /// <summary>
    ///     Leased git repository context.
    /// </summary>
    public GitLeaseContext Context { get; }
}
