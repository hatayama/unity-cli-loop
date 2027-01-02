using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// The type of the value that code works on where the source does not write the value in front of the
/// member: where the compiler calls a method on its own, as for a deconstruction, and where a pattern or
/// an initializer names a member. Who may use a protected member, and which members hide others, depends
/// on that type rather than on the one that declares the member.
/// </summary>
internal static class UnnamedReceiver
{
    /// <summary>
    /// The type of the value that the compiler calls the method on, or the type that declares the method
    /// where the value is not found.
    /// </summary>
    // Why not the first value of a fitting type in all of the code: a part of it can have one as well,
    // such as an element that the collection is filled with.
    internal static ITypeSymbol FindTypeForCall(SemanticModel semanticModel, SyntaxNode node, IMethodSymbol called)
    {
        return node switch
        {
            InitializerExpressionSyntax initializer => FindFilledTypeOrNull(semanticModel, initializer),
            AssignmentExpressionSyntax assignment => FindTakenApartOrNull(
                semanticModel.GetDeconstructionInfo(assignment), semanticModel.GetTypeInfo(assignment.Right).Type, called),
            CommonForEachStatementSyntax forEach => FindLoopedTypeOrNull(semanticModel, forEach, called),
            RecursivePatternSyntax pattern => FindMatchedTypeOrNull(semanticModel, pattern),
            _ => FindNearestValue(semanticModel, node, called)
        } is ITypeSymbol type && IsOrDerivesFrom(type, called.ContainingType)
            ? type
            : called.ContainingType;
    }

    /// <summary>
    /// The type of the value whose member the name stands for in a property pattern or an object
    /// initializer, or null for any other name.
    /// </summary>
    internal static ITypeSymbol FindTypeForNameOrNull(SemanticModel semanticModel, SyntaxNode name)
    {
        return name.Parent switch
        {
            NameColonSyntax { Parent: SubpatternSyntax { Parent: { Parent: RecursivePatternSyntax pattern } } } =>
                FindMatchedTypeOrNull(semanticModel, pattern),
            AssignmentExpressionSyntax { Parent: InitializerExpressionSyntax initializer } assignment
                when assignment.Left == name && initializer.IsKind(SyntaxKind.ObjectInitializerExpression) =>
                FindFilledTypeOrNull(semanticModel, initializer),
            _ => null
        };
    }

    /// <summary>The type of the object that the initializer sets members of or adds elements to.</summary>
    internal static ITypeSymbol FindFilledTypeOrNull(SemanticModel semanticModel, InitializerExpressionSyntax initializer)
    {
        return initializer.Parent switch
        {
            BaseObjectCreationExpressionSyntax creation => semanticModel.GetTypeInfo(creation).Type,
            AssignmentExpressionSyntax assignment => semanticModel.GetTypeInfo(assignment.Left).Type,
            _ => null
        };
    }

    private static ITypeSymbol FindMatchedTypeOrNull(SemanticModel semanticModel, RecursivePatternSyntax pattern)
    {
        return (semanticModel.GetOperation(pattern) as IRecursivePatternOperation)?.MatchedType;
    }

    // Why by what is called: the loop works on the sequence, on what walks through it, and on an element,
    // and the method can be one that several of them have.
    private static ITypeSymbol FindLoopedTypeOrNull(
        SemanticModel semanticModel,
        CommonForEachStatementSyntax forEach,
        IMethodSymbol called)
    {
        ForEachStatementInfo info = semanticModel.GetForEachStatementInfo(forEach);
        if (info.GetEnumeratorMethod != null
            && SymbolEqualityComparer.Default.Equals(AccessibilityRules.UnreducedMethod(info.GetEnumeratorMethod), called))
        {
            return semanticModel.GetTypeInfo(forEach.Expression).Type;
        }

        return (forEach is ForEachVariableStatementSyntax parts
                ? FindTakenApartOrNull(semanticModel.GetDeconstructionInfo(parts), info.ElementType, called)
                : null)
            ?? info.GetEnumeratorMethod?.ReturnType;
    }

    // The type of the value that the deconstruction calls the method on: the whole one or a part of it.
    private static ITypeSymbol FindTakenApartOrNull(DeconstructionInfo info, ITypeSymbol valueType, IMethodSymbol called)
    {
        if (info.Method != null && SymbolEqualityComparer.Default.Equals(AccessibilityRules.UnreducedMethod(info.Method), called))
        {
            return valueType;
        }

        // Why not the parts of a single value: Roslyn throws when it is asked for those of one that a
        // user-defined conversion stores.
        if (info.Conversion != null)
        {
            return null;
        }

        ITypeSymbol[] partTypes = ImplicitCallTargets.PartTypesOf(info, valueType);
        return info.Nested
            .Select((part, index) => FindTakenApartOrNull(part, partTypes.ElementAtOrDefault(index), called))
            .FirstOrDefault(type => type != null);
    }

    // Why outwards from the node: the value that a clause of a query works on stands beside it.
    private static ITypeSymbol FindNearestValue(SemanticModel semanticModel, SyntaxNode node, IMethodSymbol called)
    {
        return node.AncestorsAndSelf()
            .TakeWhile(around => around is not MemberDeclarationSyntax)
            .SelectMany(around => around.DescendantNodesAndSelf())
            .OfType<ExpressionSyntax>()
            .Select(expression => semanticModel.GetTypeInfo(expression).Type)
            .FirstOrDefault(type => IsOrDerivesFrom(type, called.ContainingType));
    }

    private static bool IsOrDerivesFrom(ITypeSymbol type, INamedTypeSymbol baseType)
    {
        for (ITypeSymbol current = type; current != null; current = current.BaseType)
        {
            if (SymbolEqualityComparer.Default.Equals(current.OriginalDefinition, baseType.OriginalDefinition))
            {
                return true;
            }
        }

        return false;
    }
}
