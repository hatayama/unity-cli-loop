using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>
/// Tells which code has the compiler fill in the name of the member around it, for a
/// [CallerMemberName] parameter, and which name that is.
/// </summary>
internal static class CallerNames
{
    private const string CallerMemberNameAttribute = "System.Runtime.CompilerServices.CallerMemberNameAttribute";

    /// <summary>
    /// Whether the code leaves out an argument of a member with such a parameter. True as well when
    /// it leaves out another one, and when only one of several overloads that it may mean has such a
    /// parameter: a name too many is harmless, and one too few is not.
    /// </summary>
    internal static bool MayBeAskedForIn(
        SemanticModel semanticModel,
        PatchBindingCompilation patchBinding,
        SyntaxNode code)
    {
        return code.DescendantNodesAndSelf()
            .SelectMany(node => ImplicitCallTargets.FindCalledMethods(semanticModel, node)
                .Concat(MembersUsedWithArgumentsLeftOut(semanticModel, patchBinding, node)))
            .SelectMany(ParametersOf)
            .Any(parameter => parameter.GetAttributes().Any(
                attribute => attribute.AttributeClass?.ToDisplayString() == CallerMemberNameAttribute));
    }

    /// <summary>
    /// The name that the compiler fills in for the code of a method or an accessor: the property of
    /// an accessor, an indexer under its name in metadata, and an explicit interface implementation
    /// without the interface.
    /// </summary>
    internal static string NameGivenBy(IMethodSymbol member)
    {
        ISymbol named = member.AssociatedSymbol ?? member;
        string name = named is IPropertySymbol { IsIndexer: true } ? named.MetadataName : named.Name;
        return name.Substring(name.LastIndexOf('.') + 1);
    }

    /// <summary>
    /// The method or accessor whose code stands at the position, which a lambda or a local function
    /// is a part of. Null outside of one.
    /// </summary>
    internal static IMethodSymbol FindMemberAroundOrNull(SemanticModel semanticModel, int position)
    {
        ISymbol member = semanticModel.GetEnclosingSymbol(position);
        while (member is IMethodSymbol { MethodKind: MethodKind.AnonymousFunction or MethodKind.LocalFunction })
        {
            member = member.ContainingSymbol;
        }

        return member as IMethodSymbol;
    }

    private static IEnumerable<ISymbol> MembersUsedWithArgumentsLeftOut(
        SemanticModel semanticModel,
        PatchBindingCompilation patchBinding,
        SyntaxNode node)
    {
        if (node is not InvocationExpressionSyntax
            and not BaseObjectCreationExpressionSyntax
            and not ElementAccessExpressionSyntax
            and not ElementBindingExpressionSyntax
            and not ImplicitElementAccessSyntax)
        {
            return Enumerable.Empty<ISymbol>();
        }

        int givenCount = node.ChildNodes().OfType<BaseArgumentListSyntax>().FirstOrDefault()?.Arguments.Count ?? 0;
        return MembersThatMayBeMeantBy(semanticModel, patchBinding, node)
            .Where(member => ParametersOf(member).Count() > givenCount);
    }

    // Why the patch's binding too: it alone sees a non-public member of a file that the reload was
    // not given.
    private static IEnumerable<ISymbol> MembersThatMayBeMeantBy(
        SemanticModel semanticModel,
        PatchBindingCompilation patchBinding,
        SyntaxNode node)
    {
        SymbolInfo info = semanticModel.GetSymbolInfo(node);
        if (info.Symbol != null)
        {
            return new[] { info.Symbol };
        }

        SymbolInfo patchInfo = patchBinding.ModelFor(semanticModel.SyntaxTree).GetSymbolInfo(node);
        return patchInfo.Symbol != null
            ? info.CandidateSymbols.Append(patchInfo.Symbol)
            : info.CandidateSymbols.Concat(patchInfo.CandidateSymbols);
    }

    private static IEnumerable<IParameterSymbol> ParametersOf(ISymbol member)
    {
        return member switch
        {
            IPropertySymbol indexer => indexer.Parameters,
            IMethodSymbol method => method.Parameters,
            _ => Enumerable.Empty<IParameterSymbol>()
        };
    }
}
