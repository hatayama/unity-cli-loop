using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

/// <summary>
/// The assemblies that hot reload made for the classes which an edit added, in this reload or an earlier one.
/// </summary>
internal static class IntroducedTypeAssemblies
{
    // Keep in sync with HotReloadConstants.IntroducedTypeArtifactAssemblyNamePrefix.
    private const string NamePrefix = "UloopIntroducedTypes_";

    internal static bool Include(IAssemblySymbol assembly)
    {
        return assembly.Name.StartsWith(NamePrefix, StringComparison.Ordinal);
    }

    /// <summary>
    /// The form of the type that runs, with all of its members: the one of the last compile, or else the one
    /// in an assembly that hot reload made. Null for a class that only the edited source has.
    /// </summary>
    internal static INamedTypeSymbol FindRunningTypeOrNull(
        Compilation compilation,
        IAssemblySymbol targetAssemblyOrNull,
        INamedTypeSymbol declared)
    {
        string name = ConstDriftCollector.ToReflectionMetadataName(declared);
        if (targetAssemblyOrNull?.GetTypeByMetadataName(name) is INamedTypeSymbol compiled)
        {
            return compiled;
        }

        IAssemblySymbol holder = compilation.SourceModule.ReferencedAssemblySymbols
            .Where(Include)
            .FirstOrDefault(assembly => assembly.GetTypeByMetadataName(name) != null);
        return holder == null
            ? null
            : WorkerCompiledAssemblySymbols.ResolveWithAllMembers(
                (CSharpCompilation)compilation, compilation.GetMetadataReference(holder)).GetTypeByMetadataName(name);
    }
}
