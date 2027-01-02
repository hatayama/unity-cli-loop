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
    /// <summary>
    /// The method out of reach that a call bound to <paramref name="invokedSymbol"/> runs, or null
    /// when the call reaches its target without an accessor. For an extension method called on its
    /// receiver ('x.M()') that is the static method, which has the receiver as its first parameter.
    /// </summary>
    // Why the static method: the symbol of 'x.M()' is not MethodKind.Ordinary, so a check of that
    // symbol took the call for one that needs nothing, and the shim called the method and failed.
    internal static IMethodSymbol FindTargetOutOfReachOrNull(ISymbol invokedSymbol)
    {
        if (invokedSymbol is not IMethodSymbol invokedMethod)
        {
            return null;
        }

        IMethodSymbol target = AccessibilityRules.UnreducedMethod(invokedMethod);
        return target.MethodKind == MethodKind.Ordinary && AccessibilityRules.IsInaccessibleFromExternalAssembly(target)
            ? target
            : null;
    }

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

        ISymbol invokedSymbol = AccessibilityRules.BoundSymbolOrNull(semanticModel, invocation);
        IMethodSymbol methodSymbol = FindTargetOutOfReachOrNull(invokedSymbol);
        if (methodSymbol == null)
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
        if (addedMemberAccess.IsAddedMethod(methodSymbol)
            || addedMemberAccess.IsAddedExtensionMethod(methodSymbol))
        {
            return false;
        }

        rejectReason = FindArgumentRejectReason(semanticModel, invocation, invokedSymbol, methodSymbol);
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
        ISymbol invokedSymbol,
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
        int receiverArgumentCount = invokedSymbol is IMethodSymbol { MethodKind: MethodKind.ReducedExtension } ? 1 : 0;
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
}
