namespace LiteVerify.SourceGen.Discovery;

/// <summary>
///     Tracking step names registered with <see cref="VerificationManifestGenerator" /> for
///     incremental generator caching diagnostics and tests.
/// </summary>
internal static class GeneratorStepNames
{
    /// <summary>
    ///     Pipeline stage extracting the assembly name and display identity from the compilation.
    /// </summary>
    public const string AssemblyIdentity = "AssemblyIdentity";

    /// <summary>
    ///     Pipeline stage extracting discovered verification methods from candidate type declarations.
    /// </summary>
    public const string MethodDiscovery = "MethodDiscovery";

    /// <summary>
    ///     Pipeline stage collecting all non-empty method batches into a value-equatable array.
    /// </summary>
    public const string CollectedMethods = "CollectedMethods";
}
