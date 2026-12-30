using LiteVerify.Fixtures.Workspace.Git;

namespace LiteVerify.Verification.Support;

/// <summary>
///     Git repository template fixture seeded once per session and leased with worktree support.
/// </summary>
public sealed class SampleGitRepoTemplate : GitRepoTemplate<SampleGitRepoState>
{
    /// <inheritdoc />
    protected override async ValueTask SeedTemplateAsync(GitSeedContext context, CancellationToken cancellationToken)
    {
        context.WriteFile("README.md", "liteverify-seed\n");
        var addResult = await context.RunGitAsync(["add", "."], cancellationToken).ConfigureAwait(false);
        addResult.ExpectSuccess("staging seed files should succeed");

        var commitResult = await context.RunGitAsync(["commit", "-m", "Initial seed"], cancellationToken).ConfigureAwait(false);
        commitResult.ExpectSuccess("creating initial seed commit should succeed");
    }

    /// <inheritdoc />
    protected override ValueTask<SampleGitRepoState> CreateLeaseStateAsync(
        GitLeaseContext context,
        CancellationToken cancellationToken)
    {
        return ValueTask.FromResult(new SampleGitRepoState(context));
    }
}
