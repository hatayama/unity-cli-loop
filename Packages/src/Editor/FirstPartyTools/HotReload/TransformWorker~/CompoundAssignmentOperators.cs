using System;
using Microsoft.CodeAnalysis.CSharp;

/// <summary>
/// The compound assignments that a rewrite can take apart into a read, a binary operator and a
/// write.
/// </summary>
internal static class CompoundAssignmentOperators
{
    /// <summary>
    /// Whether <paramref name="assignmentKind"/> has such an operator. '??=' has none, because it
    /// writes only when it has read null.
    /// </summary>
    internal static bool IsSupported(SyntaxKind assignmentKind)
    {
        return OperatorOrNone(assignmentKind) != SyntaxKind.None;
    }

    /// <summary>
    /// The binary expression that computes what the compound assignment writes. Only for a kind that
    /// <see cref="IsSupported"/> accepts.
    /// </summary>
    internal static SyntaxKind OperatorOf(SyntaxKind assignmentKind)
    {
        SyntaxKind binaryKind = OperatorOrNone(assignmentKind);
        if (binaryKind == SyntaxKind.None)
        {
            throw new InvalidOperationException(
                "Unsupported compound assignment kind reached the rewrite: " + assignmentKind);
        }

        return binaryKind;
    }

    private static SyntaxKind OperatorOrNone(SyntaxKind assignmentKind)
    {
        return assignmentKind switch
        {
            SyntaxKind.AddAssignmentExpression => SyntaxKind.AddExpression,
            SyntaxKind.SubtractAssignmentExpression => SyntaxKind.SubtractExpression,
            SyntaxKind.MultiplyAssignmentExpression => SyntaxKind.MultiplyExpression,
            SyntaxKind.DivideAssignmentExpression => SyntaxKind.DivideExpression,
            SyntaxKind.ModuloAssignmentExpression => SyntaxKind.ModuloExpression,
            SyntaxKind.AndAssignmentExpression => SyntaxKind.BitwiseAndExpression,
            SyntaxKind.ExclusiveOrAssignmentExpression => SyntaxKind.ExclusiveOrExpression,
            SyntaxKind.OrAssignmentExpression => SyntaxKind.BitwiseOrExpression,
            SyntaxKind.LeftShiftAssignmentExpression => SyntaxKind.LeftShiftExpression,
            SyntaxKind.RightShiftAssignmentExpression => SyntaxKind.RightShiftExpression,
            SyntaxKind.UnsignedRightShiftAssignmentExpression => SyntaxKind.UnsignedRightShiftExpression,
            _ => SyntaxKind.None
        };
    }
}
