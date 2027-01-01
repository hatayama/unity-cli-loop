using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

// Where an assignment writes rather than reads, and which accessor a write calls. Parentheses
// around a target do not change what it is: `(a.P) = 1` sets P exactly as `a.P = 1` does, and so
// does `(a.P, b) = t`. A check that judges the access inside the parentheses by its direct parent
// reads it as a read, and a rewrite that takes the receiver from the direct left side aims the
// write at the running instance, so a check that asks whether a node is assigned, or which
// instance an assignment writes, should ask here. So should a check that asks which accessor a
// write needs: a ref-returning property has no setter, and a check that looks for one finds none.
internal static class AssignmentTargetRules
{
    internal static ExpressionSyntax Unparenthesized(ExpressionSyntax expression)
    {
        ExpressionSyntax current = expression;
        while (current is ParenthesizedExpressionSyntax parenthesized)
        {
            current = parenthesized.Expression;
        }

        return current;
    }

    /// <summary>
    /// The member access that the node is the name of, or the node itself, so that the name and the
    /// access around it are judged as the same use.
    /// </summary>
    // Why a `?.` member binding needs no case: before C# 14 it can only be read, as any other parent is.
    internal static SyntaxNode AccessedExpression(SyntaxNode node)
    {
        return node.Parent is MemberAccessExpressionSyntax memberAccess && memberAccess.Name == node
            ? memberAccess
            : node;
    }

    /// <summary>
    /// The assignment whose left side is the node, through any parentheses around it, or null.
    /// </summary>
    internal static AssignmentExpressionSyntax AssignmentTargetedBy(SyntaxNode node)
    {
        SyntaxNode target = OutermostParentheses(node);
        return target.Parent is AssignmentExpressionSyntax assignment && assignment.Left == target
            ? assignment
            : null;
    }

    /// <summary>
    /// Whether the assignment is `P = { ... }` inside an object initializer, which reads P and fills
    /// what it returns, never setting it.
    /// </summary>
    internal static bool IsNestedInitializer(AssignmentExpressionSyntax assignment)
    {
        return assignment.Right is InitializerExpressionSyntax;
    }

    /// <summary>
    /// Whether the node is an element, at any depth and through any parentheses, of a tuple that an
    /// assignment deconstructs into.
    /// </summary>
    internal static bool IsDeconstructionTarget(SyntaxNode node)
    {
        SyntaxNode target = OutermostParentheses(node);
        bool isElement = false;
        while (target.Parent is ArgumentSyntax argument && argument.Parent is TupleExpressionSyntax tuple)
        {
            target = tuple;
            isElement = true;
        }

        return isElement && AssignmentTargetedBy(target) != null;
    }

    /// <summary>
    /// Whether the node is a deconstruction element that sets the property through its setter. A
    /// ref-returning property has no setter to call: the deconstruction writes through the
    /// reference its getter returns, the accessor a read of it calls too.
    /// </summary>
    internal static bool IsDeconstructedThroughSetter(IPropertySymbol property, SyntaxNode node)
    {
        return !IsWrittenThroughGetter(property) && IsDeconstructionTarget(node);
    }

    /// <summary>
    /// The accessor through which a write to the property stores its value: the setter, or the
    /// getter of a ref-returning property, whose returned reference the write stores through. A
    /// compound assignment or an increment also reads through the getter; this names only the
    /// store. Null when the property has no such accessor.
    /// </summary>
    internal static IMethodSymbol AccessorCalledByWrite(IPropertySymbol property)
    {
        return IsWrittenThroughGetter(property) ? property.GetMethod : property.SetMethod;
    }

    /// <summary>
    /// Whether <paramref name="access"/> calls the getter, the setter, or both, of the property or
    /// indexer it names. A simple assignment, an initializer and a deconstruction only store; a
    /// nested initializer ('P = { ... }') only reads, filling what P returns, and calls nothing when
    /// there is nothing to fill; a compound assignment,
    /// an increment and a decrement read and store; every other use, a property pattern included,
    /// reads. Parentheses around the access change nothing.
    /// </summary>
    internal static (bool Reads, bool Writes) AccessorsCalledBy(SyntaxNode access)
    {
        AssignmentExpressionSyntax assignment = AssignmentTargetedBy(access);
        if (assignment != null && IsNestedInitializer(assignment))
        {
            return (ReadsWhatItFills(assignment), false);
        }

        if (assignment != null)
        {
            return (!assignment.IsKind(SyntaxKind.SimpleAssignmentExpression), true);
        }

        if (IsIncrementedOrDecremented(access))
        {
            return (true, true);
        }

        return IsDeconstructionTarget(access) ? (false, true) : (true, false);
    }

    private static bool IsIncrementedOrDecremented(SyntaxNode access)
    {
        SyntaxNode operand = OutermostParentheses(access);
        return operand.Parent is PrefixUnaryExpressionSyntax prefix
                && (prefix.IsKind(SyntaxKind.PreIncrementExpression) || prefix.IsKind(SyntaxKind.PreDecrementExpression))
            || operand.Parent is PostfixUnaryExpressionSyntax postfix
                && (postfix.IsKind(SyntaxKind.PostIncrementExpression) || postfix.IsKind(SyntaxKind.PostDecrementExpression));
    }

    /// <summary>
    /// Whether <paramref name="access"/> calls an accessor of the property that code outside the
    /// assembly cannot call. An accessor the property lacks counts as one.
    /// </summary>
    internal static bool CallsAccessorOutOfReach(IPropertySymbol property, SyntaxNode access)
    {
        (bool reads, bool writes) = AccessorsCalledBy(access);
        return (reads && AccessibilityRules.IsInaccessibleAccessor(property.GetMethod))
            || (writes && AccessibilityRules.IsInaccessibleAccessor(AccessorCalledByWrite(property)));
    }

    /// <summary>
    /// Whether an assignment to the property inside an object initializer needs an accessor that
    /// code outside the assembly cannot call.
    /// </summary>
    // Why the store counts for `P = { ... }` as well, which only calls the getter: what stands
    // inside the braces has uses that fail when the closure runs and that nothing refuses yet, so
    // a property without a setter stays refused.
    internal static bool IsInitializerOutOfReach(IPropertySymbol property, AssignmentExpressionSyntax assignment)
    {
        return AccessibilityRules.IsInaccessibleAccessor(AccessorCalledByWrite(property))
            || (ReadsWhatItFills(assignment) && AccessibilityRules.IsInaccessibleAccessor(property.GetMethod));
    }

    // Why not for `P = { }` or `P = { Q = { } }`: with nothing to fill, the compiler calls no
    // accessor at all.
    private static bool ReadsWhatItFills(AssignmentExpressionSyntax assignment)
    {
        return assignment.Right is InitializerExpressionSyntax filled
            && filled.Expressions.Any(element => element is not AssignmentExpressionSyntax inner
                || !IsNestedInitializer(inner)
                || ReadsWhatItFills(inner));
    }

    private static bool IsWrittenThroughGetter(IPropertySymbol property)
    {
        return property.ReturnsByRef || property.ReturnsByRefReadonly;
    }

    private static SyntaxNode OutermostParentheses(SyntaxNode node)
    {
        SyntaxNode current = node;
        while (current.Parent is ParenthesizedExpressionSyntax parenthesized)
        {
            current = parenthesized;
        }

        return current;
    }
}
