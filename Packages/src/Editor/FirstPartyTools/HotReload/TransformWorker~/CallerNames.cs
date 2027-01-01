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
        IAssemblySymbol targetAssembly,
        SyntaxNode code)
    {
        // Why two bindings, also where the first one finds a member: the patch's alone sees the non-public
        // members of a file that the reload was not given, and may prefer one of those. It sees those of
        // other assemblies as well, which the patch itself cannot use.
        SemanticModel patchModel = patchBinding.ModelFor(semanticModel.SyntaxTree);
        return code.DescendantNodesAndSelf()
            .SelectMany(node => ParametersLeftOutAt(semanticModel, node).Concat(
                ParametersLeftOutAt(patchModel, node).Where(parameter => PatchBindingPickComparison.IsOfThePatchedAssembly(
                    parameter.ContainingSymbol,
                    patchModel.Compilation,
                    targetAssembly))))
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

    private static IEnumerable<IParameterSymbol> ParametersLeftOutAt(SemanticModel binding, SyntaxNode node)
    {
        switch (node)
        {
            case InitializerExpressionSyntax elements when elements.IsKind(SyntaxKind.CollectionInitializerExpression):
                return elements.Expressions.SelectMany(element => ParametersLeftOutByElement(binding, element));
            case InvocationExpressionSyntax:
            case BaseObjectCreationExpressionSyntax:
            case ElementAccessExpressionSyntax:
            case ElementBindingExpressionSyntax:
            case ImplicitElementAccessSyntax:
                ArgumentSyntax[] arguments = node.ChildNodes()
                    .OfType<BaseArgumentListSyntax>()
                    .SelectMany(list => list.Arguments)
                    .ToArray();
                return MembersIn(binding.GetSymbolInfo(node))
                    .SelectMany(ParametersOf)
                    .Where(parameter => !IsGiven(parameter, arguments));
            default:
                return ImplicitCallTargets.FindCalledMethods(binding, node).SelectMany(ParametersOf);
        }
    }

    // An element of a collection initializer is the argument of a call to Add, or the list of them.
    private static IEnumerable<IParameterSymbol> ParametersLeftOutByElement(
        SemanticModel binding,
        ExpressionSyntax element)
    {
        int givenCount = element is InitializerExpressionSyntax list ? list.Expressions.Count : 1;
        return MembersIn(binding.GetCollectionInitializerSymbolInfo(element))
            .SelectMany(ParametersOf)
            .Where(parameter => parameter.Ordinal >= givenCount);
    }

    private static bool IsGiven(IParameterSymbol parameter, ArgumentSyntax[] arguments)
    {
        return arguments.Any(argument => argument.NameColon?.Name.Identifier.ValueText == parameter.Name)
            || (parameter.Ordinal < arguments.Length && arguments[parameter.Ordinal].NameColon == null);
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
