namespace LiteVerify.Fixtures.Roslyn.Compilation;

/// <summary>
///     Represents an in-memory C# source file supplied to a Roslyn verification compilation.
/// </summary>
public sealed class RoslynSourceFile
{
    /// <summary>
    ///     Logical file path attached to the parsed syntax tree and used for diagnostic locations
    ///     and per-file analyzer options.
    /// </summary>
    public required string Path { get; init; }

    /// <summary>
    ///     C# source text parsed into the compilation.
    /// </summary>
    public required string Content { get; init; }
}
