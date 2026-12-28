namespace LiteVerify.Abstractions.Fixtures;

/// <summary>
///     Selects how a leased fixture isolates test mutations from sibling tests.
/// </summary>
public enum IsolationMode
{
    /// <summary>
    ///     Wraps test work inside a transaction or savepoint rolled back at lease disposal.
    /// </summary>
    Savepoint = 0,

    /// <summary>
    ///     Clones an independent database from a pre-baked template for full multi-connection isolation.
    /// </summary>
    ClonedDatabase = 1,

    /// <summary>
    ///     Reuses a pooled database and truncates modified tables between tests.
    /// </summary>
    TableReset = 2,

    /// <summary>
    ///     Shares a read-only pre-baked state without mutation cleanup.
    /// </summary>
    ReadOnly = 3,

    /// <summary>
    ///     Constructs an isolated in-memory fixture instance per test.
    /// </summary>
    IsolatedInstance = 4,
}
