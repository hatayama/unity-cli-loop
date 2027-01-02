using System;
using System.Collections.Generic;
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
    /// The types of the values that the compiler calls the method on, of which a deconstruction can have
    /// several. It is the type that declares the method where none is found.
    /// </summary>
    // Why not the first value of a fitting type in all of the code: a part of it can have one as well,
    // such as an element that the collection is filled with.
    internal static IReadOnlyList<ITypeSymbol> FindTypesForCall(SemanticModel semanticModel, SyntaxNode node, IMethodSymbol called)
    {
        ITypeSymbol[] types = (node switch
            {
                InitializerExpressionSyntax initializer => new[] { FindFilledTypeOrNull(semanticModel, initializer) },
                AssignmentExpressionSyntax assignment => FindTakenApart(
                    semanticModel.GetDeconstructionInfo(assignment), semanticModel.GetTypeInfo(assignment.Right).Type, called),
                CommonForEachStatementSyntax forEach => FindLooped(semanticModel, forEach, called),
                RecursivePatternSyntax pattern => new[] { FindMatchedTypeOrNull(semanticModel, pattern) },
                _ => new[] { FindNearestValue(semanticModel, node, called) }
            })
            .Where(type => IsOrDerivesFrom(type, called.ContainingType))
            .ToArray();
        return types.Length == 0 ? new ITypeSymbol[] { called.ContainingType } : types;
    }

    /// <summary>
    /// The type of the value whose member the name stands for in a property pattern, an object
    /// initializer or a 'with', or null for any other name.
    /// </summary>
    internal static ITypeSymbol FindTypeForNameOrNull(SemanticModel semanticModel, SyntaxNode name)
    {
        return name.Parent switch
        {
            NameColonSyntax { Parent: SubpatternSyntax { Parent: { Parent: RecursivePatternSyntax pattern } } } =>
                FindMatchedTypeOrNull(semanticModel, pattern),
            AssignmentExpressionSyntax { Parent: InitializerExpressionSyntax initializer } assignment
                when assignment.Left == name && !initializer.IsKind(SyntaxKind.CollectionInitializerExpression) =>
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
            WithExpressionSyntax copy => semanticModel.GetTypeInfo(copy.Expression).Type,
            _ => null
        };
    }

    private static ITypeSymbol FindMatchedTypeOrNull(SemanticModel semanticModel, RecursivePatternSyntax pattern)
    {
        return (semanticModel.GetOperation(pattern) as IRecursivePatternOperation)?.MatchedType;
    }

    // Why by what is called: the loop works on the sequence, on what walks through it, and on an element,
    // and the method can be one that several of them have.
    private static IEnumerable<ITypeSymbol> FindLooped(
        SemanticModel semanticModel,
        CommonForEachStatementSyntax forEach,
        IMethodSymbol called)
    {
        ForEachStatementInfo info = semanticModel.GetForEachStatementInfo(forEach);
        if (info.GetEnumeratorMethod != null
            && SymbolEqualityComparer.Default.Equals(AccessibilityRules.UnreducedMethod(info.GetEnumeratorMethod), called))
        {
            return new[] { semanticModel.GetTypeInfo(forEach.Expression).Type };
        }

        return (forEach is ForEachVariableStatementSyntax parts
                ? FindTakenApart(semanticModel.GetDeconstructionInfo(parts), info.ElementType, called)
                : Enumerable.Empty<ITypeSymbol>())
            .Append(info.GetEnumeratorMethod?.ReturnType);
    }

    // The types of the values that the deconstruction calls the method on: the whole one and parts of it.
    private static IEnumerable<ITypeSymbol> FindTakenApart(DeconstructionInfo info, ITypeSymbol valueType, IMethodSymbol called)
    {
        bool isCalled = info.Method != null
            && SymbolEqualityComparer.Default.Equals(AccessibilityRules.UnreducedMethod(info.Method), called);
        ITypeSymbol[] whole = isCalled ? new[] { valueType } : Array.Empty<ITypeSymbol>();

        // Why not the parts of a single value: Roslyn throws when it is asked for those of one that a
        // user-defined conversion stores.
        if (info.Conversion != null)
        {
            return whole;
        }

        ITypeSymbol[] partTypes = ImplicitCallTargets.PartTypesOf(info, valueType);
        return whole.Concat(info.Nested
            .SelectMany((part, index) => FindTakenApart(part, partTypes.ElementAtOrDefault(index), called)));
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
