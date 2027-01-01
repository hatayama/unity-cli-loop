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
    /// Whether the code leaves out the argument of such a parameter. True as well when only one of
    /// several overloads that it may mean has one: a name too many is harmless, and one too few is not.
    /// </summary>
    internal static bool MayBeAskedForIn(
        SemanticModel semanticModel,
        PatchBindingCompilation patchBinding,
        SyntaxNode code)
    {
        return code.DescendantNodesAndSelf()
            .SelectMany(node => ImplicitCallTargets.FindCalledMethods(semanticModel, node)
                .SelectMany(ParametersOf)
                .Concat(ParametersLeftOutBy(semanticModel, patchBinding, node)))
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

    private static IEnumerable<IParameterSymbol> ParametersLeftOutBy(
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
            return Enumerable.Empty<IParameterSymbol>();
        }

        ArgumentSyntax[] arguments = node.ChildNodes()
            .OfType<BaseArgumentListSyntax>()
            .SelectMany(list => list.Arguments)
            .ToArray();
        return MembersThatMayBeMeantBy(semanticModel, patchBinding, node)
            .SelectMany(ParametersOf)
            .Where(parameter => !IsGiven(parameter, arguments));
    }

    private static bool IsGiven(IParameterSymbol parameter, ArgumentSyntax[] arguments)
    {
        return arguments.Any(argument => argument.NameColon?.Name.Identifier.ValueText == parameter.Name)
            || (parameter.Ordinal < arguments.Length && arguments[parameter.Ordinal].NameColon == null);
    }

    // Why the patch's binding too, also where this one finds a member: it alone sees the non-public
    // members of a file that the reload was not given, and may prefer one of those.
    private static IEnumerable<ISymbol> MembersThatMayBeMeantBy(
        SemanticModel semanticModel,
        PatchBindingCompilation patchBinding,
        SyntaxNode node)
    {
        return MembersIn(semanticModel.GetSymbolInfo(node))
            .Concat(MembersIn(patchBinding.ModelFor(semanticModel.SyntaxTree).GetSymbolInfo(node)));
    }

    private static IEnumerable<ISymbol> MembersIn(SymbolInfo info)
    {
        return info.Symbol == null ? info.CandidateSymbols : new[] { info.Symbol };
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
