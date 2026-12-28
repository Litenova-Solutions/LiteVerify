namespace LiteVerify.Abstractions.Discovery;

/// <summary>
///     Exact source file location of a compiled verification method for IDE Test Explorer navigation.
/// </summary>
/// <param name="FilePath">The absolute source file path captured at compile time.</param>
/// <param name="Line">The 1-based line number of the method declaration.</param>
/// <param name="Column">The 1-based column number of the method declaration.</param>
public readonly record struct SourceLocation(string FilePath, int Line, int Column);
