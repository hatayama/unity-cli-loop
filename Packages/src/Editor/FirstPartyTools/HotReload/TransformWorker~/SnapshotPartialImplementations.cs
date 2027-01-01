using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>
/// Which methods the files of a run held a body for at the last compile. The running assembly keeps
/// the body of a partial method that the edit deletes, and looks the same as with one that a source
/// generator wrote: only the sources of the last compile tell the two apart.
/// </summary>
internal sealed class SnapshotPartialImplementations
{
    internal static readonly SnapshotPartialImplementations None = new SnapshotPartialImplementations(
        Array.Empty<string>(),
        Array.Empty<SyntaxTree>(),
        CSharpParseOptions.Default);

    private readonly string[] _knownSources;
    private readonly bool _isEverySourceKnown;
    private readonly IReadOnlyList<SyntaxTree> _otherParts;
    private readonly CSharpParseOptions _parseOptions;

    private IReadOnlyList<IMethodSymbol> _implementations;

    /// <param name="snapshotSources">The source of each file, or null for one that is not known.</param>
    /// <param name="otherParts">The unchanged parts of the types, from files outside the run.</param>
    internal SnapshotPartialImplementations(
        IReadOnlyList<string> snapshotSources,
        IReadOnlyList<SyntaxTree> otherParts,
        CSharpParseOptions parseOptions)
    {
        if (snapshotSources == null)
        {
            throw new ArgumentNullException(nameof(snapshotSources));
        }

        _otherParts = otherParts ?? throw new ArgumentNullException(nameof(otherParts));

        _knownSources = snapshotSources.Where(source => source != null).ToArray();
        _isEverySourceKnown = _knownSources.Length == snapshotSources.Count;
        _parseOptions = parseOptions;
    }

    /// <summary>
    /// Whether one of the files held a body for the method, or may have: the source of a file is not
    /// always known. Only a method that compiles without a body counts as one that may have lost it.
    /// </summary>
    /// <param name="compilation">What the edited sources are bound in.</param>
    internal bool MayHold(IMethodSymbol definition, Compilation compilation)
    {
        // Why read on the first question: nearly every run has no call that asks it.
        _implementations ??= ReadImplementations(compilation);
        return _implementations.Any(implementation => AccessibilityRules.HaveTheSameSignature(implementation, definition))
            || (!_isEverySourceKnown && MayStayUnimplemented(definition));
    }

    // Why bound: both parts may spell the same type differently. Why the global usings of the
    // compilation and the other parts: the files may name types through them.
    private IReadOnlyList<IMethodSymbol> ReadImplementations(Compilation compilation)
    {
        SyntaxTree[] snapshotTrees = _knownSources
            .Select(source => CSharpSyntaxTree.ParseText(source, _parseOptions))
            .ToArray();
        Compilation snapshot = compilation.RemoveAllSyntaxTrees()
            .AddSyntaxTrees(compilation.SyntaxTrees.Where(tree => tree.FilePath == WorkerGlobalUsingBindingTree.TreePath))
            .AddSyntaxTrees(_otherParts)
            .AddSyntaxTrees(snapshotTrees);
        return snapshotTrees.SelectMany(tree => ReadImplementations(snapshot.GetSemanticModel(tree))).ToArray();
    }

    private static IEnumerable<IMethodSymbol> ReadImplementations(SemanticModel snapshotModel)
    {
        return snapshotModel.SyntaxTree.GetRoot()
            .DescendantNodes(node => node is not BlockSyntax)
            .OfType<MethodDeclarationSyntax>()
            .Where(method => method.Body != null || method.ExpressionBody != null)
            .Select(method => snapshotModel.GetDeclaredSymbol(method))
            .Where(method => method != null);
    }

    // The language asks for a body as soon as a partial method has an access modifier.
    private static bool MayStayUnimplemented(IMethodSymbol definition)
    {
        return definition.DeclaringSyntaxReferences
            .Select(reference => reference.GetSyntax())
            .OfType<MethodDeclarationSyntax>()
            .All(declaration => !declaration.Modifiers.Any(modifier => SyntaxFacts.IsAccessibilityModifier(modifier.Kind())));
    }
}
