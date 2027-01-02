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
using io.github.hatayama.UnityCliLoop.FirstPartyTools;

internal static class AddedCallSiteGuard
{
    internal static void SkipBodiesThatCannotUseAddedMethods(
        List<TypeEmitState> typeEmitStates,
        AddedMethodCatalog addedMethodCatalog,
        AddedFieldCatalog addedFieldCatalog,
        AddedPropertyCatalog addedPropertyCatalog,
        List<WorkerSkipped> skipped)
    {
        bool progressed;
        do
        {
            progressed = false;
            if (AddedPropertyAccessorGuard.SkipUnavailableAccessors(
                typeEmitStates,
                addedPropertyCatalog,
                addedMethodCatalog,
                addedFieldCatalog,
                skipped))
            {
                progressed = true;
            }

            foreach (TypeEmitState typeState in typeEmitStates)
            {
                // Why per state (not one model for the run): the states of a group run come from
                // several trees, and a SemanticModel only answers for the tree it was built from.
                SemanticModel semanticModel = typeState.SourceUnit.SemanticModel;
                List<QueuedShimMethod> remaining = new List<QueuedShimMethod>();
                foreach (QueuedShimMethod queued in typeState.QueuedMethods)
                {
                    SyntaxNode bodyNode =
                        (SyntaxNode)queued.MethodDeclaration.Body ?? queued.MethodDeclaration.ExpressionBody;
                    WorkerReason skipReason;
                    string calledAddedMethodKey;
                    (skipReason, calledAddedMethodKey) = EvaluateAddedCallSiteSkipReason(
                        bodyNode,
                        semanticModel,
                        typeState.SourceUnit.ConditionalCalls,
                        addedMethodCatalog,
                        addedFieldCatalog,
                        addedPropertyCatalog,
                        typeState.TypeSymbol);
                    if (skipReason != null)
                    {
                        skipped.Add(new WorkerSkipped
                        {
                            SourceProjectRelativePath = typeState.SourceUnit.Input.ProjectRelativePath,
                            Method = WorkerMethodKeys.FormatMethodLabelNamed(queued.MethodSymbol, queued.EntryMethodName),
                            Reason = skipReason,
                            CalledAddedMethodKey = calledAddedMethodKey,
                            MethodKey = calledAddedMethodKey == null ? null : queued.MethodKey
                        });
                        if (queued.IsAddedMethod)
                        {
                            addedMethodCatalog.Unregister(queued.MethodKey);
                        }

                        progressed = true;
                        continue;
                    }

                    AddedEventStorePolicy.RequireBindings(bodyNode, semanticModel, typeState.AddedEvents, addedFieldCatalog);
                    remaining.Add(queued);
                }

                typeState.QueuedMethods.Clear();
                typeState.QueuedMethods.AddRange(remaining);
            }
        }
        while (progressed);
    }

    internal static (WorkerReason Reason, string CalledAddedMethodKey) EvaluateAddedCallSiteSkipReason(
        SyntaxNode bodyNode,
        SemanticModel semanticModel,
        ConditionalCalls conditionalCalls,
        AddedMethodCatalog addedMethodCatalog,
        AddedFieldCatalog addedFieldCatalog,
        AddedPropertyCatalog addedPropertyCatalog = null,
        INamedTypeSymbol enclosingType = null)
    {
        if (bodyNode == null)
        {
            return (null, null);
        }

        foreach (InvocationExpressionSyntax invocation in bodyNode.DescendantNodesAndSelf()
            .OfType<InvocationExpressionSyntax>())
        {
            if (NameofRules.IsNameofInvocation(invocation))
            {
                continue;
            }

            // Why resolved: see AddedMethodCallResolver; an unbound call to a skipped added method
            // would otherwise be let through.
            ISymbol symbol = AccessibilityRules.ResolvedSymbolOrNull(semanticModel, invocation);
            if (symbol is not IMethodSymbol resolvedMethod)
            {
                continue;
            }

            IMethodSymbol methodSymbol = DeclarationOf(resolvedMethod);
            string calledKey = WorkerMethodKeys.BuildMethodKeyFromSymbol(methodSymbol);
            // Why the receiver spine (not a WhenNotNull ancestor walk): other?.Inner.AddedPing()
            // and other?.Get().AddedPing() walk left to a MemberBinding. An ancestor walk also
            // matches argument-list / lambda invocations that are ordinary rewrite targets.
            if (IsConditionalAccessReceiverSpine(invocation.Expression)
                && addedMethodCatalog.IsClassifiedAdded(calledKey))
            {
                return (WorkerReason.Of(HotReloadWorkerReasonCode.AddedMethodConditionalAccess), null);
            }

            if (addedMethodCatalog.IsUnavailableAdded(calledKey))
            {
                // Why the display string and not calledKey: the key spells a nested type the way
                // metadata does, and the reader has to find the call in C# source. ToDisplayString
                // is the source spelling, nested types included.
                return (
                    WorkerReason.Of(
                        HotReloadWorkerReasonCode.AddedMethodUnavailableAddedCall,
                        methodSymbol.ToDisplayString()),
                    calledKey);
            }
        }

        (ExpressionSyntax methodGroup, IMethodSymbol groupMethod) =
            FindAddedMethodGroup(bodyNode, semanticModel, addedMethodCatalog);
        if (methodGroup != null)
        {
            return (DescribeAddedMethodGroup(methodGroup, groupMethod), null);
        }

        WorkerReason compilerCallReason = AddedCompilerCallGuard.FindSkipReasonOrNull(
            conditionalCalls.FindNodesThatRun(bodyNode),
            semanticModel,
            addedMethodCatalog,
            addedPropertyCatalog);
        if (compilerCallReason != null)
        {
            return (compilerCallReason, null);
        }

        WorkerReason propertyReason = AddedPropertyBodyScan.EvaluateAddedPropertySkipReason(
            bodyNode,
            semanticModel,
            addedPropertyCatalog,
            enclosingType);
        if (propertyReason != null)
        {
            return (propertyReason, null);
        }

        return (AddedFieldSkipEvaluator.EvaluateAddedFieldSkipReason(bodyNode, semanticModel, addedFieldCatalog), null);
    }

    // Why the reason follows where the group is used: a '+=' handler is fixed by subscribing a
    // lambda, while a lambda on the right of '-=' removes a different delegate, so each use is
    // told the step that applies to it.
    private static WorkerReason DescribeAddedMethodGroup(ExpressionSyntax methodGroup, IMethodSymbol groupMethod)
    {
        SyntaxKind handlerAssignmentKind = EventAccessorRules.FindHandlerAssignmentKind(methodGroup);
        if (handlerAssignmentKind == SyntaxKind.SubtractAssignmentExpression)
        {
            return WorkerReason.Of(HotReloadWorkerReasonCode.AddedMethodMethodGroupUnsubscription, groupMethod.Name);
        }

        HotReloadWorkerReasonCode code = handlerAssignmentKind == SyntaxKind.AddAssignmentExpression
            ? HotReloadWorkerReasonCode.AddedMethodMethodGroupSubscription
            : HotReloadWorkerReasonCode.AddedMethodMethodGroupReference;
        string example = groupMethod.MethodKind == MethodKind.ReducedExtension
            && methodGroup is MemberAccessExpressionSyntax receiverAccess
                ? MethodGroupLambdaExample.BuildSuffixOnReceiver(groupMethod, receiverAccess)
                : MethodGroupLambdaExample.BuildSuffix(groupMethod);
        return WorkerReason.Of(code, groupMethod.Name, example);
    }

    /// <summary>
    /// The first use of an added method as a method group in the body (not a call and not inside
    /// nameof), with the method it names, or (null, null) when there is none.
    /// </summary>
    internal static (ExpressionSyntax MethodGroup, IMethodSymbol Method) FindAddedMethodGroup(
        SyntaxNode bodyNode,
        SemanticModel semanticModel,
        AddedMethodCatalog addedMethodCatalog)
    {
        // Why simple names and not only identifiers: a group with type arguments and no receiver
        // ('M<int>') is a GenericName, and missing it let the body reach the shim compile.
        foreach (SimpleNameSyntax name in bodyNode.DescendantNodesAndSelf().OfType<SimpleNameSyntax>())
        {
            if (IsInvocationCalleeName(name) || NameofRules.IsInsideNameofArgument(name))
            {
                continue;
            }

            IMethodSymbol methodSymbol = FindAddedMethod(name, semanticModel, addedMethodCatalog);
            if (methodSymbol != null)
            {
                // Why the member access is returned for 'this.M': the '+=' or '-=' it is the
                // handler of sees the whole access, not its name.
                ExpressionSyntax site = name.Parent is MemberAccessExpressionSyntax access && access.Name == name
                    ? access
                    : name;
                return (site, methodSymbol);
            }
        }

        foreach (MemberAccessExpressionSyntax access in bodyNode.DescendantNodesAndSelf()
            .OfType<MemberAccessExpressionSyntax>())
        {
            if ((access.Parent is InvocationExpressionSyntax invocation && invocation.Expression == access)
                || NameofRules.IsInsideNameofArgument(access))
            {
                continue;
            }

            IMethodSymbol methodSymbol = FindAddedMethod(access, semanticModel, addedMethodCatalog);
            if (methodSymbol != null)
            {
                return (access, methodSymbol);
            }
        }

        return (null, null);
    }

    private static IMethodSymbol FindAddedMethod(
        ExpressionSyntax expression,
        SemanticModel semanticModel,
        AddedMethodCatalog addedMethodCatalog)
    {
        // Why resolved: a method group converted to a delegate over a BCL twin type
        // ('Func<Memory<int>, int> f = AddedM;') binds to nothing with accessibility ignored.
        if (AccessibilityRules.ResolvedSymbolOrNull(semanticModel, expression) is not IMethodSymbol resolvedMethod)
        {
            return null;
        }

        // Why the declaration for the key: a method group is keyed like a call. The group's own form
        // is returned, since the reason's example lambda takes the parameters the delegate takes.
        return addedMethodCatalog.IsClassifiedAdded(WorkerMethodKeys.BuildMethodKeyFromSymbol(DeclarationOf(resolvedMethod)))
            ? resolvedMethod
            : null;
    }

    /// <summary>
    /// The declaration a resolved call or method group names, which is what an added method is
    /// classified under: an extension method written on a receiver in its static form, and a
    /// constructed generic method, or a method of a constructed generic type, as declared.
    /// </summary>
    private static IMethodSymbol DeclarationOf(IMethodSymbol resolvedMethod)
    {
        // Why the original definition: 'AddedEcho<int>(int, int)' and the declared
        // 'AddedEcho<T>(T, int)' build different keys once a parameter type names a type
        // parameter, so a call to a skipped generic method would not be seen as skipped.
        return AddedMethodCallResolver.StaticFormOf(resolvedMethod).OriginalDefinition;
    }

    internal static bool IsInvocationCalleeName(SimpleNameSyntax name)
    {
        if (name.Parent is InvocationExpressionSyntax invocation && invocation.Expression == name)
        {
            return true;
        }

        if (name.Parent is MemberAccessExpressionSyntax memberAccess
            && memberAccess.Name == name
            && memberAccess.Parent is InvocationExpressionSyntax memberInvocation
            && memberInvocation.Expression == memberAccess)
        {
            return true;
        }

        if (name.Parent is MemberBindingExpressionSyntax memberBinding
            && memberBinding.Name == name
            && memberBinding.Parent is InvocationExpressionSyntax bindingInvocation
            && bindingInvocation.Expression == memberBinding)
        {
            return true;
        }

        return false;
    }

    // What: whether the expression starts at the '.A' or '[0]' of a conditional access around it
    // ('.A.B' of 'x?.A.B()'), so that it means nothing on its own.
    // Why unknown→false: MemberBinding/ElementBinding can appear as the leftmost receiver
    // only along MemberAccess / ElementAccess / Invocation / postfix ! / ConditionalAccess /
    // Parenthesized. Cast / new / await / ternary / literals are complete expressions;
    // ExtractReceiver splices them as valid source. Returning true here would skip ordinary
    // calls with a "conditional access" reason and would suppress accessor rewrite of private
    // methods on those receivers.
    internal static bool IsConditionalAccessReceiverSpine(ExpressionSyntax expression)
    {
        ExpressionSyntax current = expression;
        while (current != null)
        {
            if (current is MemberBindingExpressionSyntax || current is ElementBindingExpressionSyntax)
            {
                return true;
            }

            ExpressionSyntax unwrapped = TryUnwrapReceiverSpineExpression(current);
            if (unwrapped != null)
            {
                current = unwrapped;
                continue;
            }

            return false;
        }

        return false;
    }

    internal static ExpressionSyntax TryUnwrapReceiverSpineExpression(ExpressionSyntax expression)
    {
        if (expression is MemberAccessExpressionSyntax memberAccess)
        {
            return memberAccess.Expression;
        }

        if (expression is ElementAccessExpressionSyntax elementAccess)
        {
            return elementAccess.Expression;
        }

        if (expression is InvocationExpressionSyntax innerInvocation)
        {
            return innerInvocation.Expression;
        }

        if (expression is PostfixUnaryExpressionSyntax postfix
            && postfix.IsKind(SyntaxKind.SuppressNullableWarningExpression))
        {
            return postfix.Operand;
        }

        if (expression is ConditionalAccessExpressionSyntax conditionalAccess)
        {
            return conditionalAccess.Expression;
        }

        if (expression is ParenthesizedExpressionSyntax parenthesized)
        {
            return parenthesized.Expression;
        }

        return null;
    }

    internal static string[] CollectCalledAddedMethodKeys(
        SyntaxNode bodyNode,
        SemanticModel semanticModel,
        AddedMethodCatalog addedMethodCatalog,
        AddedPropertyCatalog addedPropertyCatalog,
        string selfMethodKey)
    {
        if (bodyNode == null)
        {
            return Array.Empty<string>();
        }

        HashSet<string> keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (InvocationExpressionSyntax invocation in bodyNode.DescendantNodesAndSelf()
            .OfType<InvocationExpressionSyntax>())
        {
            if (NameofRules.IsNameofInvocation(invocation))
            {
                continue;
            }

            AddedMethodBinding binding = AddedMethodCallResolver.ResolveBindingOrNull(
                invocation,
                semanticModel,
                addedMethodCatalog,
                out _);
            if (binding == null || binding.MethodKey == selfMethodKey)
            {
                continue;
            }

            keys.Add(binding.MethodKey);
        }

        CollectReferencedAddedPropertyAccessorKeys(
            bodyNode,
            semanticModel,
            addedPropertyCatalog,
            selfMethodKey,
            keys);

        if (keys.Count == 0)
        {
            return Array.Empty<string>();
        }

        string[] result = new string[keys.Count];
        keys.CopyTo(result);
        return result;
    }

    private static void CollectReferencedAddedPropertyAccessorKeys(
        SyntaxNode bodyNode,
        SemanticModel semanticModel,
        AddedPropertyCatalog addedPropertyCatalog,
        string selfMethodKey,
        HashSet<string> keys)
    {
        if (addedPropertyCatalog == null)
        {
            return;
        }

        foreach (ExpressionSyntax expression in bodyNode.DescendantNodesAndSelf().OfType<ExpressionSyntax>())
        {
            // Why skip the name node: a qualified write such as this.P = v also yields the bare
            // name as a child expression, which reads as a get and would pull the getter into the
            // dependency set of a caller that only writes.
            if (IsMemberAccessName(expression))
            {
                continue;
            }

            IPropertySymbol propertySymbol = semanticModel.GetSymbolInfo(expression).Symbol as IPropertySymbol;
            AddedPropertyBinding binding = addedPropertyCatalog.FindBySymbolOrNull(propertySymbol);
            if (binding == null || binding.UnavailableReason != null)
            {
                continue;
            }

            AddedMethodBinding accessor = IsPropertyWrite(expression)
                ? binding.Setter
                : binding.Getter;
            if (accessor != null && accessor.MethodKey != selfMethodKey)
            {
                keys.Add(accessor.MethodKey);
            }
        }
    }

    private static bool IsMemberAccessName(ExpressionSyntax expression)
    {
        if (expression.Parent is MemberAccessExpressionSyntax memberAccess)
        {
            return memberAccess.Name == expression;
        }

        return expression.Parent is MemberBindingExpressionSyntax memberBinding
            && memberBinding.Name == expression;
    }

    private static bool IsPropertyWrite(ExpressionSyntax expression)
    {
        return expression.Parent is AssignmentExpressionSyntax assignment
            && assignment.Left == expression;
    }
}
