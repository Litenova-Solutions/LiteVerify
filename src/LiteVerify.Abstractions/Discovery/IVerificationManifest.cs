namespace LiteVerify.Abstractions.Discovery;

/// <summary>
///     Compile-time generated registry providing zero-reflection access to every test in an assembly.
/// </summary>
public interface IVerificationManifest
{
    /// <summary>
    ///     Every compiled test descriptor contained in this manifest.
    /// </summary>
    IReadOnlyList<TestDescriptor> Tests { get; }
}
