using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// The user-defined operators and conversions that the compiler calls for an expression. Most of
/// them stand nowhere in the source: a value converts itself where another type is expected.
/// </summary>
internal static class OperatorCallTargets
{
    internal static IEnumerable<IMethodSymbol> FindCalledOperators(SemanticModel semanticModel, SyntaxNode node)
    {
        return node is ExpressionSyntax expression
            ? OperationsOf(semanticModel, expression).SelectMany(OperatorsCalledBy).Where(method => method != null)
            : Enumerable.Empty<IMethodSymbol>();
    }

    // The operation that the expression stands for, and those that the compiler wraps around its
    // value. Why only conversions and unary operators: a lambda and the call that takes it are
    // implicit in a query as well, and what follows them belongs to another expression.
    private static IEnumerable<IOperation> OperationsOf(SemanticModel semanticModel, ExpressionSyntax expression)
    {
        IOperation operation = semanticModel.GetOperation(expression);
        while (operation != null)
        {
            yield return operation;
            operation = operation.Parent is { IsImplicit: true } and (IConversionOperation or IUnaryOperation)
                ? operation.Parent
                : null;
        }
    }

    private static IEnumerable<IMethodSymbol> OperatorsCalledBy(IOperation operation)
    {
        return operation switch
        {
            IConversionOperation conversion => new[] { conversion.OperatorMethod },
            IUnaryOperation unary => new[] { unary.OperatorMethod },
            IBinaryOperation binary => new[] { binary.OperatorMethod },
            IIncrementOrDecrementOperation step => new[] { step.OperatorMethod },
            ICompoundAssignmentOperation assignment => new[]
            {
                assignment.InConversion.MethodSymbol,
                assignment.OperatorMethod,
                assignment.OutConversion.MethodSymbol
            },
            _ => Enumerable.Empty<IMethodSymbol>()
        };
    }
}
