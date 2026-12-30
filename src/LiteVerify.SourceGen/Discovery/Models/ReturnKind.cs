namespace LiteVerify.SourceGen.Discovery.Models;

/// <summary>
///     Supported return shapes for discovered verification methods.
/// </summary>
internal enum ReturnKind
{
    /// <summary>
    ///     Synchronous <see langword="void" /> return.
    /// </summary>
    Void,

    /// <summary>
    ///     Asynchronous <c>Task</c> return.
    /// </summary>
    Task,

    /// <summary>
    ///     Asynchronous <c>ValueTask</c> return.
    /// </summary>
    ValueTask,
}
