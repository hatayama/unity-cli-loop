using System;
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
            ? OperationsOf(semanticModel, expression)
                .SelectMany(operation => OperatorsCalledBy(semanticModel, operation))
                .Where(method => method != null)
            : Enumerable.Empty<IMethodSymbol>();
    }

    /// <summary>
    /// The conversions that the compiler calls to turn a value of one type into another. Those of a
    /// tuple are the ones of its elements.
    /// </summary>
    internal static IEnumerable<IMethodSymbol> FindConversionOperators(
        Compilation compilation,
        ITypeSymbol from,
        ITypeSymbol to)
    {
        if (from == null || to == null)
        {
            return Enumerable.Empty<IMethodSymbol>();
        }

        if (WithoutNullable(from) is INamedTypeSymbol { IsTupleType: true } fromTuple
            && WithoutNullable(to) is INamedTypeSymbol { IsTupleType: true } toTuple)
        {
            return fromTuple.TupleElements
                .Zip(toTuple.TupleElements, (fromElement, toElement) =>
                    FindConversionOperators(compilation, fromElement.Type, toElement.Type))
                .SelectMany(operators => operators);
        }

        IMethodSymbol conversion = compilation.ClassifyConversion(from, to).MethodSymbol;
        return conversion == null ? Enumerable.Empty<IMethodSymbol>() : new[] { conversion };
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

    private static IEnumerable<IMethodSymbol> OperatorsCalledBy(SemanticModel semanticModel, IOperation operation)
    {
        return operation switch
        {
            // Why again by the types when it names none: it does not name the ones of tuple elements.
            IConversionOperation { OperatorMethod: null } conversion => FindConversionOperators(
                semanticModel.Compilation,
                conversion.Operand.Type,
                conversion.Type),
            IConversionOperation conversion => new[] { conversion.OperatorMethod },
            IUnaryOperation unary => new[] { unary.OperatorMethod },
            IBinaryOperation binary => new[] { binary.OperatorMethod },
            ITupleBinaryOperation comparison => ComparisonOperatorsOf(comparison.LeftOperand.Type)
                .Concat(ComparisonOperatorsOf(comparison.RightOperand.Type)),
            ICoalesceOperation coalesce => FindConversionOperators(
                semanticModel.Compilation,
                WithoutNullable(coalesce.Value.Type),
                coalesce.Type),
            // A value without such an operator counts as a number that it converts to and from.
            IIncrementOrDecrementOperation { OperatorMethod: null } step => ConversionsOf(step.Target.Type),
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

    // What a comparison of two tuples may call for their elements. Why every one that can serve it: the
    // operation does not tell which ones it calls, and an operator is always public, so the visibility
    // of the type that declares it decides for all of them.
    private static IEnumerable<IMethodSymbol> ComparisonOperatorsOf(ITypeSymbol type)
    {
        ITypeSymbol operand = WithoutNullable(type);
        if (operand is INamedTypeSymbol { IsTupleType: true } tuple)
        {
            return tuple.TupleElements.SelectMany(element => ComparisonOperatorsOf(element.Type));
        }

        return ConversionsOf(operand).Concat(OperatorsOf(operand).Where(method => method.Name
            is WellKnownMemberNames.EqualityOperatorName
            or WellKnownMemberNames.InequalityOperatorName
            or WellKnownMemberNames.TrueOperatorName
            or WellKnownMemberNames.FalseOperatorName));
    }

    private static IEnumerable<IMethodSymbol> ConversionsOf(ITypeSymbol type)
    {
        return OperatorsOf(WithoutNullable(type)).Where(method => method.MethodKind == MethodKind.Conversion);
    }

    private static IEnumerable<IMethodSymbol> OperatorsOf(ITypeSymbol type)
    {
        return type == null
            ? Enumerable.Empty<IMethodSymbol>()
            : type.GetMembers().OfType<IMethodSymbol>().Where(
                method => method.MethodKind is MethodKind.UserDefinedOperator or MethodKind.Conversion);
    }

    private static ITypeSymbol WithoutNullable(ITypeSymbol type)
    {
        return type is INamedTypeSymbol { OriginalDefinition: { SpecialType: SpecialType.System_Nullable_T } } nullable
            ? nullable.TypeArguments[0]
            : type;
    }
}
