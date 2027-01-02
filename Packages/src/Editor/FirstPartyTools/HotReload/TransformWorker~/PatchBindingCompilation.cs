using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>
/// What: the run's binding compilation as the patch's compile sees it: the same trees and
/// references, with every member of the referenced assemblies imported and accessibility ignored.
/// The patch is compiled against a copy of the assembly where every member is public, so a use
/// binds here to the member the patch would call, private and protected members of compiled types
/// included, which the worker's own binding imports only through their public surface.
/// </summary>
internal sealed class PatchBindingCompilation
{
    private readonly CSharpCompilation _compilation;
    private readonly Dictionary<SyntaxTree, SemanticModel> _models = new Dictionary<SyntaxTree, SemanticModel>();

    /// <summary>
    /// What: wraps <paramref name="bindingCompilation"/> with every metadata member imported. The
    /// compilation is created lazily by Roslyn, so a run that never asks pays only for this object.
    /// The target assembly is the one the patch runs in, or null when the run could not read it.
    /// </summary>
    internal PatchBindingCompilation(CSharpCompilation bindingCompilation, IAssemblySymbol targetAssemblyOrNull)
    {
        if (bindingCompilation == null)
        {
            throw new ArgumentNullException(nameof(bindingCompilation));
        }

        _compilation = bindingCompilation.WithOptions(
            bindingCompilation.Options.WithMetadataImportOptions(MetadataImportOptions.All));
        TargetAssemblyOrNull = targetAssemblyOrNull;
    }

    /// <summary>The assembly that the patch runs in, or null when the run could not read it.</summary>
    internal IAssemblySymbol TargetAssemblyOrNull { get; }

    /// <summary>
    /// The methods of which the patch calls one. That is a single method where it is known, also one
    /// that <paramref name="semanticModel"/>, the worker's own binding of the same tree, does not see.
    /// It is each that the arguments may fit where neither binding resolves the call, as for an argument
    /// of an edited type that the compiled method knows as another one. One that the edit adds comes
    /// along where the call may mean it and the worker does not see that.
    /// </summary>
    internal IReadOnlyList<IMethodSymbol> FindCallableMethods(SemanticModel semanticModel, InvocationExpressionSyntax invocation)
    {
        IMethodSymbol seen = AccessibilityRules.BoundSymbolOrNull(semanticModel, invocation) as IMethodSymbol;
        SymbolInfo patchInfo = ModelFor(invocation.SyntaxTree).GetSymbolInfo(invocation);
        // Why not for every method that this binding finds: the patch sees only what is public in an
        // assembly other than the target.
        IMethodSymbol called = patchInfo.Symbol is IMethodSymbol patched && (seen == null || IsOfTheTarget(patched))
            ? patched
            : seen;
        IEnumerable<IMethodSymbol> known = called != null
            ? new[] { called }
            : patchInfo.CandidateSymbols
                .OfType<IMethodSymbol>()
                .Where(candidate => HiddenCandidateApplicability.MayApplyToCompiledParameters(
                    ModelFor(invocation.SyntaxTree),
                    invocation,
                    candidate.Parameters,
                    TargetAssemblyOrNull));
        return known
            .Concat(new CompiledCopyUses(semanticModel, TargetAssemblyOrNull, new[] { invocation }).FindAddedFor(invocation))
            .ToArray();
    }

    /// <summary>
    /// Whether the member is one that the assembly which the patch runs in was compiled with.
    /// </summary>
    internal bool IsOfTheTarget(ISymbol member)
    {
        return TargetAssemblyOrNull != null && member.ContainingAssembly.Identity.Equals(TargetAssemblyOrNull.Identity);
    }

    /// <summary>
    /// What: the accessibility-ignoring model of <paramref name="tree"/>, which must be one of the
    /// binding compilation's trees.
    /// </summary>
    internal SemanticModel ModelFor(SyntaxTree tree)
    {
        if (_models.TryGetValue(tree, out SemanticModel model))
        {
            return model;
        }

        if (!_compilation.ContainsSyntaxTree(tree))
        {
            throw new ArgumentException("The tree is not one of the binding compilation's trees.", nameof(tree));
        }

        model = _compilation.GetSemanticModel(tree, ignoreAccessibility: true);
        _models.Add(tree, model);
        return model;
    }
}
