namespace LiteVerify.SourceGen.Discovery.Models;

/// <summary>
///     Element unpacking shape yielded by a <c>[CaseSource]</c> member.
/// </summary>
internal enum CaseSourceKind
{
    /// <summary>
    ///     Single value passed directly to one case parameter.
    /// </summary>
    SingleValue,

    /// <summary>
    ///     <c>ValueTuple</c> unpacked via <c>.Item1</c>, <c>.Item2</c>, and nested <c>Rest</c> accessors.
    /// </summary>
    Tuple,

    /// <summary>
    ///     <c>object?[]</c> unpacked via indexer casts.
    /// </summary>
    ObjectArray,
}
