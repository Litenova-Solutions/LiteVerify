using LiteVerify.SourceGen.Discovery.Models;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace LiteVerify.SourceGen.Discovery;

/// <summary>
///     Roslyn incremental source generator that discovers LiteVerify attributes at compile time and
///     emits a zero-reflection <c>IVerificationManifest</c> with exact ECMA-335 identities and file spans.
/// </summary>
[Generator(LanguageNames.CSharp)]
public sealed class VerificationManifestGenerator : IIncrementalGenerator
{
    /// <inheritdoc />
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var assemblyIdentity = context.CompilationProvider
            .Select(static (compilation, _) => new AssemblyIdentityModel(
                compilation.AssemblyName ?? string.Empty,
                compilation.Assembly.Identity.GetDisplayName()))
            .WithTrackingName(GeneratorStepNames.AssemblyIdentity);

        var typeModels = context.SyntaxProvider
            .CreateSyntaxProvider(
                static (node, _) => node is ClassDeclarationSyntax or RecordDeclarationSyntax,
                static (ctx, ct) => SuiteMethodExtractor.ExtractMethodsFromType(ctx, ct))
            .Where(static models => !models.IsEmpty)
            .WithTrackingName(GeneratorStepNames.MethodDiscovery)
            .Collect()
            .Select(static (batches, _) => EquatableArray<EquatableArray<DiscoveredMethodModel>>.From(batches))
            .WithTrackingName(GeneratorStepNames.CollectedMethods);

        var combined = assemblyIdentity.Combine(typeModels);

        context.RegisterSourceOutput(
            combined,
            static (spc, pair) => ManifestSourceWriter.Emit(spc, pair.Left, pair.Right));
    }
}
