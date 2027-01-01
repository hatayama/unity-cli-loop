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

internal sealed class HarmonyAccessorShimRewrite
{
    private readonly ShimBodyRewriter _rewriter;

    internal HarmonyAccessorShimRewrite(ShimBodyRewriter rewriter)
    {
        _rewriter = rewriter;
    }

    internal SyntaxNode TryRewriteUnownedAddedFieldRead(SimpleNameSyntax node, ISymbol symbol)
    {
        if (AssignmentTargetRules.AssignmentTargetedBy(node) != null
            || AddedFieldShimRewrite.IsIncrementOperand(node)
            || NameofRules.IsInsideNameofArgument(node))
        {
            return null;
        }

        return _rewriter.AddedFields.TryRewriteAddedFieldRead(
            symbol,
            SyntaxFactory.IdentifierName(TransformWorkerProgramMarker.InstanceParameterName),
            node);
    }

    internal SyntaxNode TryRewriteNameAsAccessorRead(SimpleNameSyntax node, ISymbol symbol)
    {
        // nameof(...) and assignment left sides must keep a member-reference shape: qualify only,
        // never rewrite to an accessor read (Func<> call results are not assignable).
        bool suppressAccessorRead = NameofRules.IsInsideNameofArgument(node)
            || AssignmentTargetRules.AssignmentTargetedBy(node) != null;
        if (!_rewriter.AppliesAccessorRewrite(node) || suppressAccessorRead)
        {
            return null;
        }

        return TryRewriteInaccessibleRead(
            symbol,
            SyntaxFactory.IdentifierName(TransformWorkerProgramMarker.InstanceParameterName),
            node);
    }

    internal static SyntaxNode QualifyOwnedMemberAccess(
        SimpleNameSyntax node,
        bool isStatic,
        INamedTypeSymbol containingType)
    {
        if (isStatic)
        {
            TypeSyntax typeSyntax = SyntaxFactory.ParseTypeName(
                containingType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat));
            return SyntaxFactory.MemberAccessExpression(
                    SyntaxKind.SimpleMemberAccessExpression,
                    typeSyntax,
                    (SimpleNameSyntax)node.WithoutTrivia())
                .WithTriviaFrom(node);
        }

        return SyntaxFactory.MemberAccessExpression(
                SyntaxKind.SimpleMemberAccessExpression,
                SyntaxFactory.IdentifierName(TransformWorkerProgramMarker.InstanceParameterName),
                (SimpleNameSyntax)node.WithoutTrivia())
            .WithTriviaFrom(node);
    }

    internal ExpressionSyntax TryRewriteInaccessibleRead(
        ISymbol symbol,
        ExpressionSyntax receiverSyntax,
        SyntaxNode triviaSource)
    {
        if (symbol is IFieldSymbol fieldSymbol
            && !fieldSymbol.IsConst
            && AccessibilityRules.IsInaccessibleFromExternalAssembly(fieldSymbol))
        {
            AccessorEntry entry = _rewriter._accessorPlan.GetOrAddField(fieldSymbol);
            return CreateFieldRefInvocation(entry, _rewriter.VisitReceiver(receiverSyntax))
                .WithTriviaFrom(triviaSource);
        }

        // Every field-like event read goes through the backing field, even a public one: C#
        // rejects reading an event outside its declaring type regardless of accessibility.
        if (symbol is IEventSymbol eventSymbol)
        {
            AccessorEntry eventEntry = _rewriter._accessorPlan.GetOrAddEventBackingField(eventSymbol);
            return EventAccessorShimRewrite
                .CreateEventRead(eventEntry, _rewriter.VisitReceiver(receiverSyntax))
                .WithTriviaFrom(triviaSource);
        }

        // Why a deconstruction element is left as written: `(a.P, b) = t` calls only P's setter,
        // and the plan admits that only when the setter is accessible.
        if (symbol is IPropertySymbol propertySymbol
            && !propertySymbol.IsIndexer
            && !AssignmentTargetRules.IsDeconstructionTarget(triviaSource)
            && AccessibilityRules.IsInaccessibleAccessor(propertySymbol.GetMethod))
        {
            AccessorEntry entry = _rewriter._accessorPlan.GetOrAddPropertyGetter(propertySymbol);
            ExpressionSyntax receiver = propertySymbol.IsStatic ? null : _rewriter.VisitReceiver(receiverSyntax);
            return CreateDelegateInvocation(
                    entry.DelegateFieldName,
                    BuildAccessorArguments(receiver))
                .WithTriviaFrom(triviaSource);
        }

        return null;
    }

    /// <summary>
    /// The accessor call that stands for a call of an ordinary method out of reach, or null for any
    /// other call, of which only the parts still have to be rewritten.
    /// </summary>
    internal SyntaxNode RewriteInaccessibleCallOrNull(InvocationExpressionSyntax node, ISymbol invokedSymbol)
    {
        if (!_rewriter.AppliesAccessorRewrite(node) || invokedSymbol is not IMethodSymbol invokedMethod)
        {
            return null;
        }

        // Why unreduce: the accessor binds the static extension method, whose first parameter is
        // the receiver of a reduced call (x.M(a) becomes __M(x, a)).
        IMethodSymbol methodSymbol = AccessibilityRules.UnreducedMethod(invokedMethod);
        bool isReducedExtensionCall = invokedMethod.MethodKind == MethodKind.ReducedExtension;
        if (methodSymbol.MethodKind != MethodKind.Ordinary
            || !AccessibilityRules.IsInaccessibleFromExternalAssembly(methodSymbol))
        {
            return null;
        }

        AccessorEntry entry = _rewriter._accessorPlan.GetOrAddMethod(methodSymbol);
        List<ArgumentSyntax> arguments = new List<ArgumentSyntax>();
        if (isReducedExtensionCall || !methodSymbol.IsStatic)
        {
            ExpressionSyntax receiver = _rewriter.ExtractReceiver(node.Expression);
            arguments.Add(SyntaxFactory.Argument(_rewriter.VisitReceiver(receiver)));
        }

        foreach (ArgumentSyntax argument in node.ArgumentList.Arguments)
        {
            arguments.Add((ArgumentSyntax)_rewriter.Visit(argument));
        }

        return SyntaxFactory.InvocationExpression(
                SyntaxFactory.IdentifierName(entry.DelegateFieldName),
                SyntaxFactory.ArgumentList(SyntaxFactory.SeparatedList(arguments)))
            .WithTriviaFrom(node);
    }

    internal SyntaxNode RewritePropertyAssignment(
        AssignmentExpressionSyntax node,
        IPropertySymbol propertySymbol)
    {
        // A static property has no receiver to extract: the left side is a bare name or a type
        // name, and neither may be visited as an instance expression.
        ExpressionSyntax visitedReceiver = propertySymbol.IsStatic
            ? null
            : _rewriter.VisitReceiver(_rewriter.ExtractReceiver(node.Left));
        ExpressionSyntax visitedRight = (ExpressionSyntax)_rewriter.Visit(node.Right);
        AccessorEntry setter = _rewriter._accessorPlan.GetOrAddPropertySetter(propertySymbol);

        if (node.IsKind(SyntaxKind.SimpleAssignmentExpression))
        {
            return CreateDelegateInvocation(
                    setter.DelegateFieldName,
                    BuildAccessorArguments(visitedReceiver, visitedRight))
                .WithTriviaFrom(node);
        }

        AccessorEntry getter = _rewriter._accessorPlan.GetOrAddPropertyGetter(propertySymbol);
        ExpressionSyntax getCall = CreateDelegateInvocation(
            getter.DelegateFieldName,
            BuildAccessorArguments(visitedReceiver));
        SyntaxKind binaryKind = ShimBodyRewriter.GetCompoundAssignmentBinaryKind(node.Kind());
        ExpressionSyntax combined = AddedFieldShimRewrite.CombineCompoundOperands(binaryKind, getCall, visitedRight);
        return CreateDelegateInvocation(
                setter.DelegateFieldName,
                BuildAccessorArguments(
                    visitedReceiver,
                    AddedFieldShimRewrite.CastToAssignedType(combined, propertySymbol.Type)))
            .WithTriviaFrom(node);
    }

    /// <summary>
    /// The call of the add or remove accessor that stands for a '+=' or '-=' on an event.
    /// </summary>
    internal SyntaxNode RewriteEventSubscription(AssignmentExpressionSyntax node, IMethodSymbol accessor)
    {
        ExpressionSyntax visitedReceiver = accessor.IsStatic
            ? null
            : _rewriter.VisitReceiver(_rewriter.ExtractReceiver(node.Left));
        ExpressionSyntax visitedHandler = (ExpressionSyntax)_rewriter.Visit(node.Right);
        return CreateDelegateInvocation(
                _rewriter._accessorPlan.GetOrAddMethod(accessor).DelegateFieldName,
                BuildAccessorArguments(visitedReceiver, visitedHandler))
            .WithTriviaFrom(node);
    }

    // The delegate type of a static accessor has no receiver parameter (AccessorEntry leaves the
    // declaring type out of it), so passing one would make the shim fail to compile.
    private static ExpressionSyntax[] BuildAccessorArguments(
        ExpressionSyntax visitedReceiver,
        params ExpressionSyntax[] values)
    {
        if (visitedReceiver == null)
        {
            return values;
        }

        ExpressionSyntax[] arguments = new ExpressionSyntax[values.Length + 1];
        arguments[0] = visitedReceiver;
        values.CopyTo(arguments, 1);
        return arguments;
    }

    internal static ExpressionSyntax CreateFieldRefInvocation(
        AccessorEntry entry,
        ExpressionSyntax visitedReceiver)
    {
        if (entry.FieldSymbol.IsStatic)
        {
            return CreateDelegateInvocation(entry.DelegateFieldName, Array.Empty<ExpressionSyntax>());
        }

        return CreateDelegateInvocation(entry.DelegateFieldName, new[] { visitedReceiver });
    }

    internal static ExpressionSyntax CreateDelegateInvocation(
        string delegateFieldName,
        IReadOnlyList<ExpressionSyntax> arguments)
    {
        SeparatedSyntaxList<ArgumentSyntax> argumentList = SyntaxFactory.SeparatedList(
            arguments.Select(SyntaxFactory.Argument));
        return SyntaxFactory.InvocationExpression(
            SyntaxFactory.IdentifierName(delegateFieldName),
            SyntaxFactory.ArgumentList(argumentList));
    }

    internal (bool owned, bool isStatic, INamedTypeSymbol containingType) ResolveOwnedMember(ISymbol symbol)
    {
        INamedTypeSymbol containingType;
        bool isStatic;

        if (symbol is IMethodSymbol methodSymbol)
        {
            if (methodSymbol.IsExtensionMethod)
            {
                return (false, false, null);
            }

            containingType = methodSymbol.ContainingType;
            isStatic = methodSymbol.IsStatic;
        }
        else if (symbol is IFieldSymbol fieldSymbol)
        {
            containingType = fieldSymbol.ContainingType;
            isStatic = fieldSymbol.IsStatic;
        }
        else if (symbol is IPropertySymbol propertySymbol)
        {
            containingType = propertySymbol.ContainingType;
            isStatic = propertySymbol.IsStatic;
        }
        else if (symbol is IEventSymbol eventSymbol)
        {
            containingType = eventSymbol.ContainingType;
            isStatic = eventSymbol.IsStatic;
        }
        else
        {
            return (false, false, null);
        }

        if (containingType == null)
        {
            return (false, false, null);
        }

        if (!IsInInheritanceHierarchy(_rewriter._targetType, containingType))
        {
            return (false, false, null);
        }

        return (true, isStatic, containingType);
    }

    internal static bool IsInInheritanceHierarchy(INamedTypeSymbol derived, INamedTypeSymbol candidate)
    {
        for (INamedTypeSymbol current = derived; current != null; current = current.BaseType)
        {
            if (SymbolEqualityComparer.Default.Equals(current, candidate))
            {
                return true;
            }
        }

        return false;
    }

    internal static bool IsNameSideOfLargerExpression(SimpleNameSyntax node)
    {
        return IsMemberAccessNameSide(node)
            || IsQualifiedNameRightSide(node)
            || IsMemberBindingName(node)
            || IsObjectOrCollectionInitializerMemberName(node);
    }

    internal static bool IsLocalOrAnonymousFunctionSymbol(ISymbol symbol)
    {
        return symbol is IMethodSymbol methodSymbol
            && (methodSymbol.MethodKind == MethodKind.LocalFunction
                || methodSymbol.MethodKind == MethodKind.AnonymousFunction);
    }

    internal static bool IsMemberAccessNameSide(SimpleNameSyntax node)
    {
        return node.Parent is MemberAccessExpressionSyntax memberAccess
            && memberAccess.Name == node;
    }

    internal static bool IsQualifiedNameRightSide(SimpleNameSyntax node)
    {
        return node.Parent is QualifiedNameSyntax qualifiedName
            && qualifiedName.Right == node;
    }

    internal static bool IsMemberBindingName(SimpleNameSyntax node)
    {
        return node.Parent is MemberBindingExpressionSyntax memberBinding
            && memberBinding.Name == node;
    }

    // `new T { _field = 1 }` must keep the bare member name; qualifying to instance._field is
    // invalid inside an object/collection initializer.
    internal static bool IsObjectOrCollectionInitializerMemberName(SimpleNameSyntax node)
    {
        if (node.Parent is not AssignmentExpressionSyntax assignment || assignment.Left != node)
        {
            return false;
        }

        return assignment.Parent is InitializerExpressionSyntax;
    }

    // `x is { Member: 1 }` names a member of the matched value: the name is not an expression,
    // so it cannot take a receiver.
    internal static bool IsSubpatternMemberName(SimpleNameSyntax node)
    {
        return node.Parent is NameColonSyntax nameColon
            && nameColon.Name == node
            && nameColon.Parent is SubpatternSyntax;
    }
}
