using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;
using io.github.hatayama.UnityCliLoop.FirstPartyTools;

/// <summary>
/// Decides which calls of a method out of reach of other assemblies go through an accessor
/// delegate, and why the others cannot.
/// </summary>
internal static class AccessorCallRules
{
    internal static bool TryRegisterInvocation(
        SemanticModel semanticModel,
        InvocationExpressionSyntax invocation,
        AccessorPlan plan,
        AddedMemberAccessLookup addedMemberAccess,
        out WorkerReason rejectReason)
    {
        rejectReason = null;
        if (NameofRules.IsNameofInvocation(invocation))
        {
            return false;
        }

        ISymbol symbol = AccessibilityRules.BoundSymbolOrNull(semanticModel, invocation);
        if (symbol is not IMethodSymbol invokedMethod)
        {
            return false;
        }

        // Why unreduce first: a reduced extension call is not MethodKind.Ordinary, and returning
        // here left it unregistered and unrefused, so the shim called the method and failed.
        IMethodSymbol methodSymbol = AccessibilityRules.UnreducedMethod(invokedMethod);
        if (methodSymbol.MethodKind != MethodKind.Ordinary)
        {
            return false;
        }

        if (!AccessibilityRules.IsInaccessibleFromExternalAssembly(methodSymbol))
        {
            return false;
        }

        // Why refuse here: the shim rewrite leaves a call on a conditional-access spine as written,
        // anywhere down its receiver chain, so registering it would transplant a direct call the
        // shim cannot make.
        if (AddedCallSiteGuard.IsConditionalAccessReceiverSpine(invocation.Expression))
        {
            rejectReason = WorkerReason.Of(HotReloadWorkerReasonCode.AccessorConditionalAccessNoShape);
            return false;
        }

        rejectReason = FindMethodShapeRejectReason(methodSymbol);
        if (rejectReason != null)
        {
            return false;
        }

        // The added-method rewrite calls the shim with the argument list as written, so no delegate
        // has to carry the arguments and the compiled type has no such method to bind one to.
        if (addedMemberAccess != null
            && (addedMemberAccess.IsAddedMethod(methodSymbol)
                || addedMemberAccess.IsAddedExtensionMethod(methodSymbol)))
        {
            return false;
        }

        rejectReason = FindDelegateCallRejectReason(methodSymbol);
        if (rejectReason != null)
        {
            return false;
        }

        rejectReason = FindArgumentRejectReason(semanticModel, invocation, invokedMethod, methodSymbol);
        if (rejectReason != null)
        {
            return false;
        }

        rejectReason = NonPublicExtensionClassBind.FindRejectReasonOrNull(semanticModel, invocation, methodSymbol);
        if (rejectReason != null)
        {
            return false;
        }

        plan.GetOrAddMethod(methodSymbol);
        return true;
    }

    // The accessor delegate takes exactly the method's parameters by value, in order.
    private static WorkerReason FindArgumentRejectReason(
        SemanticModel semanticModel,
        InvocationExpressionSyntax invocation,
        IMethodSymbol invokedMethod,
        IMethodSymbol methodSymbol)
    {
        foreach (IParameterSymbol parameter in methodSymbol.Parameters)
        {
            if (parameter.RefKind != RefKind.None)
            {
                return WorkerReason.Of(HotReloadWorkerReasonCode.AccessorRefOutInParameterNotRewritten);
            }
        }

        foreach (ArgumentSyntax argument in invocation.ArgumentList.Arguments)
        {
            if (argument.NameColon != null)
            {
                return WorkerReason.Of(HotReloadWorkerReasonCode.AccessorNamedArgumentNotRewritten);
            }
        }

        // A reduced extension call passes its receiver as the first parameter, outside the list.
        int receiverArgumentCount = invokedMethod.MethodKind == MethodKind.ReducedExtension ? 1 : 0;
        if (invocation.ArgumentList.Arguments.Count + receiverArgumentCount != methodSymbol.Parameters.Length
            || HasExpandedParamsArgument(semanticModel, invocation))
        {
            return WorkerReason.Of(HotReloadWorkerReasonCode.AccessorOptionalOrParamsArgumentNotRewritten);
        }

        return null;
    }

    // Why the bound form and not the count: one element passed to a params parameter matches the
    // parameter count, yet the accessor delegate takes the array, so the element must be refused.
    // Why the enforcing binding when the first finds no call: the accessor target of a call left
    // unbound by an internal BCL copy came from that binding, so only it shows how the arguments map.
    private static bool HasExpandedParamsArgument(SemanticModel semanticModel, InvocationExpressionSyntax invocation)
    {
        IInvocationOperation operation = semanticModel.GetOperation(invocation) as IInvocationOperation
            ?? AccessibilityRules.EnforcingModel(semanticModel).GetOperation(invocation) as IInvocationOperation;
        if (operation == null)
        {
            return false;
        }

        foreach (IArgumentOperation argument in operation.Arguments)
        {
            if (argument.ArgumentKind == ArgumentKind.ParamArray)
            {
                return true;
            }
        }

        return false;
    }

    private static WorkerReason FindMethodShapeRejectReason(IMethodSymbol methodSymbol)
    {
        if (AccessibilityRules.NeedsStructInstanceReceiver(methodSymbol))
        {
            return WorkerReason.Of(HotReloadWorkerReasonCode.AccessorStructMemberNoShape);
        }

        if (methodSymbol.IsGenericMethod)
        {
            return WorkerReason.Of(HotReloadWorkerReasonCode.AccessorGenericMethodNotRewritten);
        }

        if (methodSymbol.ReturnsByRef || methodSymbol.ReturnsByRefReadonly)
        {
            return WorkerReason.Of(HotReloadWorkerReasonCode.AccessorRefReturningMethodNoShape);
        }

        // Why refuse: the accessor call is an ordinary delegate call, so it would run the method
        // and evaluate its arguments where the compiler omits the call. Why before the added-method
        // exemption: the added-method rewrite also runs the call (measured), so an added
        // [Conditional] method is refused too.
        if (BaseCallRules.IsConditional(methodSymbol))
        {
            return WorkerReason.Of(HotReloadWorkerReasonCode.AccessorConditionalMethodNotRewritten);
        }

        return null;
    }

    // What: refuses a method whose call an accessor delegate cannot carry. Only asked for a
    // method the compiled assembly holds; a method added in the same reload is called directly.
    private static WorkerReason FindDelegateCallRejectReason(IMethodSymbol methodSymbol)
    {
        // Why refuse: the accessor is a Func or Action, and a ref struct cannot be a generic
        // type argument, so the shim would not compile. Parameters count too: a call that passes a
        // Span or ReadOnlySpan binds, and its delegate would not compile either.
        if (HasRefLikeSignature(methodSymbol))
        {
            return WorkerReason.Of(HotReloadWorkerReasonCode.AccessorRefLikeSignatureNoShape);
        }

        return null;
    }

    private static bool HasRefLikeSignature(IMethodSymbol methodSymbol)
    {
        if (methodSymbol.ReturnType.IsRefLikeType)
        {
            return true;
        }

        foreach (IParameterSymbol parameter in methodSymbol.Parameters)
        {
            if (parameter.Type.IsRefLikeType)
            {
                return true;
            }
        }

        return false;
    }
}
