namespace LiteVerify.Fixtures.Workspace.Git;

/// <summary>
///     Configures directory placement and default commit identity for <see cref="GitRepoTemplate{TState}" />.
/// </summary>
public sealed class GitTemplateOptions
{
    /// <summary>
    ///     Optional parent directory holding the template session directory and cloned repositories.
    /// </summary>
    public string? RootDirectory { get; init; }

    /// <summary>
    ///     Local <c>user.name</c> configured in the initialized template repository.
    /// </summary>
    public string UserName { get; init; } = "LiteVerify";

    /// <summary>
    ///     Local <c>user.email</c> configured in the initialized template repository.
    /// </summary>
    public string UserEmail { get; init; } = "liteverify@example.invalid";

    /// <summary>
    ///     Initial branch name passed to <c>git init -b</c>.
    /// </summary>
    public string DefaultBranch { get; init; } = "main";
}
