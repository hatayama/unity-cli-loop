using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>
/// Tells on which value the compiler calls a method for syntax that names none, such as a
/// deconstruction. Whether code reaches a protected method depends on the type of that value.
/// </summary>
internal static class CompilerCallReceiver
{
    /// <summary>
    /// The type of the value, or the type that declares the method where the value is not found.
    /// </summary>
    // Why not the first value of a fitting type in all of the code: a part of it can have one as well,
    // such as an element that the collection is filled with.
    internal static ITypeSymbol FindType(SemanticModel semanticModel, SyntaxNode node, IMethodSymbol called)
    {
        return node switch
        {
            InitializerExpressionSyntax initializer => FindFilledType(semanticModel, initializer),
            AssignmentExpressionSyntax assignment => semanticModel.GetTypeInfo(assignment.Right).Type,
            CommonForEachStatementSyntax forEach => semanticModel.GetTypeInfo(forEach.Expression).Type,
            _ => FindNearestValue(semanticModel, node, called)
        } is ITypeSymbol type && IsOrDerivesFrom(type, called.ContainingType)
            ? type
            : called.ContainingType;
    }

    private static ITypeSymbol FindFilledType(SemanticModel semanticModel, InitializerExpressionSyntax initializer)
    {
        return initializer.Parent switch
        {
            BaseObjectCreationExpressionSyntax creation => semanticModel.GetTypeInfo(creation).Type,
            AssignmentExpressionSyntax assignment => semanticModel.GetTypeInfo(assignment.Left).Type,
            _ => null
        };
    }

    // Why outwards from the node: the value that a pattern or a clause of a query works on stands beside it.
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
