using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>
/// Which partial methods the files of a run implemented at the last compile. The running assembly
/// keeps an implementation that the edit deletes, and looks the same as one that a source generator
/// wrote: only the sources of the last compile tell the two apart.
/// </summary>
internal sealed class SnapshotPartialImplementations
{
    internal static readonly SnapshotPartialImplementations None = new SnapshotPartialImplementations(
        Array.Empty<string>(),
        CSharpParseOptions.Default);

    private readonly Lazy<IReadOnlyList<MethodDeclarationSyntax>> _implementations;

    // Why read on the first question: nearly every run has no call that asks it.
    internal SnapshotPartialImplementations(
        IReadOnlyList<string> snapshotSources,
        CSharpParseOptions parseOptions)
    {
        if (snapshotSources == null)
        {
            throw new ArgumentNullException(nameof(snapshotSources));
        }

        _implementations = new Lazy<IReadOnlyList<MethodDeclarationSyntax>>(
            () => snapshotSources.SelectMany(source => ReadImplementations(source, parseOptions)).ToArray());
    }

    /// <summary>
    /// Whether one of the files implemented the method. Compared by name and by the number of
    /// parameters and type parameters, because both parts may spell the same type differently.
    /// </summary>
    internal bool Hold(IMethodSymbol definition)
    {
        return definition.DeclaringSyntaxReferences
            .Select(reference => reference.GetSyntax())
            .OfType<MethodDeclarationSyntax>()
            .Any(declaration => _implementations.Value.Any(implementation => IsImplementationOf(implementation, declaration)));
    }

    private static IEnumerable<MethodDeclarationSyntax> ReadImplementations(
        string snapshotSource,
        CSharpParseOptions parseOptions)
    {
        return CSharpSyntaxTree.ParseText(snapshotSource, parseOptions)
            .GetRoot()
            .DescendantNodes(node => node is not BlockSyntax)
            .OfType<MethodDeclarationSyntax>()
            .Where(method => method.Modifiers.Any(SyntaxKind.PartialKeyword)
                && (method.Body != null || method.ExpressionBody != null));
    }

    private static bool IsImplementationOf(
        MethodDeclarationSyntax implementation,
        MethodDeclarationSyntax declaration)
    {
        return implementation.Identifier.ValueText == declaration.Identifier.ValueText
            && implementation.ParameterList.Parameters.Count == declaration.ParameterList.Parameters.Count
            && implementation.Arity == declaration.Arity
            && implementation.Parent is TypeDeclarationSyntax implementingType
            && declaration.Parent is TypeDeclarationSyntax declaringType
            && WorkerSyntaxIndex.BuildTypeMetadataNameFromSyntax(implementingType)
                == WorkerSyntaxIndex.BuildTypeMetadataNameFromSyntax(declaringType);
    }
}
