using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Collections.Immutable;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

internal sealed class AddedFieldShimRewrite
{
    private readonly ShimBodyRewriter _rewriter;

    internal AddedFieldShimRewrite(ShimBodyRewriter rewriter)
    {
        _rewriter = rewriter;
    }

    // Fields and the field-like events the store keeps share the bindings and the store calls.
    internal AddedFieldBinding FindStoreBinding(ISymbol symbol)
    {
        AddedFieldBinding binding = _rewriter._addedFieldCatalog.FindOrNull(
            AddedFieldBodyScan.FormatAddedStoreKeyOrNull(symbol));
        if (binding == null || !binding.IsStoreRewriteable)
        {
            return null;
        }

        return binding;
    }

    internal AddedFieldBinding FindAnyAddedBinding(ISymbol symbol)
    {
        return _rewriter._addedFieldCatalog.FindOrNull(AddedFieldBodyScan.FormatAddedStoreKeyOrNull(symbol));
    }

    internal SyntaxNode TryRewriteAddedFieldRead(
        ISymbol symbol,
        ExpressionSyntax receiverSyntax,
        SyntaxNode triviaSource)
    {
        AddedFieldBinding binding = FindAnyAddedBinding(symbol);
        if (binding == null || binding.UnavailableReason != null)
        {
            return null;
        }

        if (binding.IsConst)
        {
            ExpressionSyntax literal = ConstantLiteralFactory.TryCreateConstantLiteral(
                binding.ConstantValue,
                binding.FieldType);
            if (literal == null)
            {
                return null;
            }

            _rewriter._addedFieldCatalog.MarkConstFold(binding.FieldKey);
            return literal.WithTriviaFrom(triviaSource);
        }

        if (!binding.IsStoreRewriteable)
        {
            return null;
        }

        ExpressionSyntax rewrittenReceiver = receiverSyntax;
        if (!binding.IsStatic)
        {
            // Why: CSharpSyntaxRewriter does not re-visit children of a replacement node, so a
            // raw ThisExpression left in the store call would survive as `this` in the static shim.
            rewrittenReceiver = _rewriter.VisitReceiver(receiverSyntax);
        }

        return CreateAddedFieldGetOrInit(binding, rewrittenReceiver).WithTriviaFrom(triviaSource);
    }

    internal SyntaxNode RewriteAddedFieldAssignment(
        AssignmentExpressionSyntax node,
        AddedFieldBinding binding)
    {
        ExpressionSyntax receiver = ExtractAddedFieldReceiver(node.Left, binding.IsStatic);
        ExpressionSyntax visitedRight = (ExpressionSyntax)_rewriter.Visit(node.Right);
        if (node.IsKind(SyntaxKind.SimpleAssignmentExpression))
        {
            return CreateAddedFieldSet(binding, receiver, visitedRight).WithTriviaFrom(node);
        }

        ExpressionSyntax getCall = CreateAddedFieldGetOrInit(binding, receiver);
        if (binding.IsEvent)
        {
            return CreateAddedFieldSet(
                    binding,
                    receiver,
                    CombineDelegates(node.Kind(), getCall, visitedRight, binding.FieldType))
                .WithTriviaFrom(node);
        }

        SyntaxKind binaryKind = CompoundAssignmentOperators.OperatorOf(node.Kind());
        ExpressionSyntax combined = CombineCompoundOperands(binaryKind, getCall, visitedRight);
        return CreateAddedFieldSet(
                binding,
                receiver,
                CastToAssignedType(combined, binding.FieldType))
            .WithTriviaFrom(node);
    }

    internal SyntaxNode RewriteAddedFieldIncrement(
        ExpressionSyntax operand,
        AddedFieldBinding binding,
        SyntaxNode triviaSource)
    {
        ExpressionSyntax receiver = ExtractAddedFieldReceiver(operand, binding.IsStatic);
        ExpressionSyntax getCall = CreateAddedFieldGetOrInit(binding, receiver);
        SyntaxKind binaryKind = IsDecrementNode(triviaSource)
            ? SyntaxKind.SubtractExpression
            : SyntaxKind.AddExpression;
        ExpressionSyntax combined = SyntaxFactory.BinaryExpression(
            binaryKind,
            getCall,
            SyntaxFactory.LiteralExpression(
                SyntaxKind.NumericLiteralExpression,
                SyntaxFactory.Literal(1)));
        return CreateAddedFieldSet(
                binding,
                receiver,
                CastToAssignedType(combined, binding.FieldType))
            .WithTriviaFrom(triviaSource);
    }

    // Why Delegate.Combine and not '+': a lambda or a method group has no type of its own, and C#
    // only converts it to the event's delegate type on '+=' to an event, never on a binary '+'.
    // The handler is cast to that type so either converts, and the result is cast back because
    // Combine and Remove return Delegate.
    private static ExpressionSyntax CombineDelegates(
        SyntaxKind assignmentKind,
        ExpressionSyntax getCall,
        ExpressionSyntax handler,
        ITypeSymbol delegateType)
    {
        string methodName = assignmentKind == SyntaxKind.SubtractAssignmentExpression ? "Remove" : "Combine";
        ExpressionSyntax combineAccess = SyntaxFactory.ParseExpression("global::System.Delegate." + methodName);
        InvocationExpressionSyntax combined = SyntaxFactory.InvocationExpression(
            combineAccess,
            SyntaxFactory.ArgumentList(
                SyntaxFactory.SeparatedList(
                    new[]
                    {
                        SyntaxFactory.Argument(getCall),
                        SyntaxFactory.Argument(CastToAssignedType(handler, delegateType))
                    })));
        return CastToAssignedType(combined, delegateType);
    }

    internal static bool IsDecrementNode(SyntaxNode node)
    {
        if (node is PrefixUnaryExpressionSyntax prefix)
        {
            return prefix.IsKind(SyntaxKind.PreDecrementExpression);
        }

        return node is PostfixUnaryExpressionSyntax postfix
            && postfix.IsKind(SyntaxKind.PostDecrementExpression);
    }

    // Why the right operand is always parenthesized: the shim is emitted as text and parsed
    // again, and a node tree does not print the parentheses its shape implies. A right side that
    // binds looser than the operator (a lambda, a conditional, an assignment) would otherwise
    // reparse as a syntax error, or as a conditional over the partial sum that silently computes
    // a different value. Parenthesizing unconditionally avoids reimplementing C# precedence.
    internal static ExpressionSyntax CombineCompoundOperands(
        SyntaxKind binaryKind,
        ExpressionSyntax getCall,
        ExpressionSyntax right)
    {
        return SyntaxFactory.BinaryExpression(
            binaryKind,
            getCall,
            SyntaxFactory.ParenthesizedExpression(right));
    }

    // Why cast: C# compound assignment and ++/-- apply a conversion back to the assigned type
    // (byte += 1 is (byte)(byte + 1)). Emitting the binary without that conversion is CS1503.
    internal static ExpressionSyntax CastToAssignedType(ExpressionSyntax expression, ITypeSymbol assignedType)
    {
        TypeSyntax typeSyntax = SyntaxFactory.ParseTypeName(
            assignedType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat));
        return SyntaxFactory.CastExpression(
            typeSyntax,
            SyntaxFactory.ParenthesizedExpression(expression));
    }

    internal ExpressionSyntax ExtractAddedFieldReceiver(ExpressionSyntax expression, bool isStatic)
    {
        if (isStatic)
        {
            return null;
        }

        ExpressionSyntax receiver = _rewriter.ExtractReceiver(expression);
        if (receiver is ThisExpressionSyntax || receiver is BaseExpressionSyntax)
        {
            return SyntaxFactory.IdentifierName(TransformWorkerProgramMarker.InstanceParameterName);
        }

        return _rewriter.VisitReceiver(receiver);
    }

    internal InvocationExpressionSyntax CreateAddedFieldGetOrInit(
        AddedFieldBinding binding,
        ExpressionSyntax receiver)
    {
        _rewriter._addedFieldCatalog.MarkStoreRewrite(binding.FieldKey);
        string methodName = binding.IsStatic
            ? TransformWorkerProgramMarker.AddedFieldGetOrInitStaticMethodName
            : TransformWorkerProgramMarker.AddedFieldGetOrInitMethodName;
        List<ArgumentSyntax> arguments = new List<ArgumentSyntax>();
        if (!binding.IsStatic)
        {
            arguments.Add(SyntaxFactory.Argument(receiver));
        }

        arguments.Add(
            SyntaxFactory.Argument(
                SyntaxFactory.LiteralExpression(
                    SyntaxKind.StringLiteralExpression,
                    SyntaxFactory.Literal(binding.FieldKey))));
        arguments.Add(SyntaxFactory.Argument(CreateAddedFieldInitializer(binding)));
        return CreateAddedFieldStoreInvocation(methodName, binding.FieldType, arguments);
    }

    internal InvocationExpressionSyntax CreateAddedFieldSet(
        AddedFieldBinding binding,
        ExpressionSyntax receiver,
        ExpressionSyntax value)
    {
        _rewriter._addedFieldCatalog.MarkStoreRewrite(binding.FieldKey);
        string methodName = binding.IsStatic
            ? TransformWorkerProgramMarker.AddedFieldSetStaticMethodName
            : TransformWorkerProgramMarker.AddedFieldSetMethodName;
        List<ArgumentSyntax> arguments = new List<ArgumentSyntax>();
        if (!binding.IsStatic)
        {
            arguments.Add(SyntaxFactory.Argument(receiver));
        }

        arguments.Add(
            SyntaxFactory.Argument(
                SyntaxFactory.LiteralExpression(
                    SyntaxKind.StringLiteralExpression,
                    SyntaxFactory.Literal(binding.FieldKey))));
        arguments.Add(SyntaxFactory.Argument(value));
        return CreateAddedFieldStoreInvocation(methodName, binding.FieldType, arguments);
    }

    internal static ExpressionSyntax CreateAddedFieldInitializer(AddedFieldBinding binding)
    {
        if (binding.Initializer == null)
        {
            return SyntaxFactory.LiteralExpression(SyntaxKind.NullLiteralExpression);
        }

        ExpressionSyntax cloned = SyntaxFactory.ParseExpression(ToStandaloneInitializerText(binding));
        return SyntaxFactory.ParenthesizedLambdaExpression(
                SyntaxFactory.ParameterList(),
                cloned)
            .WithModifiers(SyntaxFactory.TokenList(SyntaxFactory.Token(SyntaxKind.StaticKeyword)));
    }

    // Why an array creation: '= { 1, 2 }' is only valid beside an array declaration, and as a
    // lambda body it parses as a statement block. The declared type carries the rank of every
    // dimension, so a jagged or rectangular initializer keeps its nested rows as they are. Only
    // the emitted text changes: the recorded initializer stays the one the source spells.
    private static string ToStandaloneInitializerText(AddedFieldBinding binding)
    {
        // Why without directives: this text is parsed again, without the symbols of the file.
        string initializerText = CopiedSource.TextOfPart(binding.InitializerToRun.WithoutTrivia()).ToString();
        if (!binding.Initializer.IsKind(SyntaxKind.ArrayInitializerExpression)
            || !(binding.FieldType is IArrayTypeSymbol arrayType))
        {
            return initializerText;
        }

        return "new " + arrayType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) + " " + initializerText;
    }

    internal static InvocationExpressionSyntax CreateAddedFieldStoreInvocation(
        string methodName,
        ITypeSymbol fieldType,
        List<ArgumentSyntax> arguments)
    {
        TypeSyntax storeType = SyntaxFactory.ParseTypeName(
            TransformWorkerProgramMarker.AddedFieldStoreTypeName);
        TypeSyntax typeArgument = SyntaxFactory.ParseTypeName(
            fieldType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat));
        GenericNameSyntax genericName = SyntaxFactory.GenericName(SyntaxFactory.Identifier(methodName))
            .WithTypeArgumentList(
                SyntaxFactory.TypeArgumentList(SyntaxFactory.SingletonSeparatedList(typeArgument)));
        return SyntaxFactory.InvocationExpression(
            SyntaxFactory.MemberAccessExpression(
                SyntaxKind.SimpleMemberAccessExpression,
                storeType,
                genericName),
            SyntaxFactory.ArgumentList(SyntaxFactory.SeparatedList(arguments)));
    }

    internal static bool IsIncrementOperand(SyntaxNode node)
    {
        if (node.Parent is PrefixUnaryExpressionSyntax prefix
            && AddedFieldBodyScan.IsIncrementOrDecrement(prefix.Kind()))
        {
            return true;
        }

        return node.Parent is PostfixUnaryExpressionSyntax postfix
            && AddedFieldBodyScan.IsIncrementOrDecrement(postfix.Kind());
    }
}
