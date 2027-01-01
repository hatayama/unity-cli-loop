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

internal static class AccessorAccessRegistrar
{
    /// <summary>
    /// Returns false with null rejectReason when the node is not an inaccessible access site.
    /// Returns false with a reason when the site is inaccessible but not rewriteable.
    /// Returns true when the site was registered (or was already present).
    /// </summary>
    internal static bool TryRegisterInaccessibleAccess(
        SemanticModel semanticModel,
        SyntaxNode node,
        AccessorPlan plan,
        AddedMemberAccessLookup addedMemberAccess,
        out WorkerReason rejectReason)
    {
        // Why first: a call the compiler generates has no syntax this registrar could rewrite, and
        // the node that causes it (a deconstruction assignment, a collection initializer) would
        // otherwise be taken by the branches below.
        rejectReason = ImplicitCallTargets.FindInaccessibleCallReasonOrNull(semanticModel, node);
        if (rejectReason != null)
        {
            return false;
        }

        // Why before the shape branches: a pattern link has no shape any of them could rewrite, so
        // an inaccessible member it names refuses the plan rather than being registered.
        if (node is ExpressionSyntax patternLink && PropertyPatternMemberPath.Contains(patternLink))
        {
            rejectReason = PropertyPatternMemberPath.UnreachableLinkReasonOrNull(semanticModel, patternLink);
            return false;
        }

        if (node is ObjectCreationExpressionSyntax or ImplicitObjectCreationExpressionSyntax)
        {
            return TryRegisterObjectCreation(semanticModel, node, out rejectReason);
        }

        if (node is AssignmentExpressionSyntax assignment
            && assignment.Parent is InitializerExpressionSyntax)
        {
            return TryRegisterInitializerAssignment(semanticModel, assignment, out rejectReason);
        }

        if (node is InvocationExpressionSyntax invocation)
        {
            return AccessorCallRules.TryRegisterInvocation(semanticModel, invocation, plan, addedMemberAccess, out rejectReason);
        }

        if (node is ElementAccessExpressionSyntax or ElementBindingExpressionSyntax)
        {
            return TryRegisterElementAccess(semanticModel, (ExpressionSyntax)node, out rejectReason);
        }

        if (node is MemberBindingExpressionSyntax memberBinding)
        {
            return TryRegisterMemberBinding(semanticModel, memberBinding, out rejectReason);
        }

        if (node is AssignmentExpressionSyntax propertyOrFieldAssignment)
        {
            return TryRegisterAssignment(
                semanticModel,
                propertyOrFieldAssignment,
                plan,
                addedMemberAccess,
                out rejectReason);
        }

        if (node is MemberAccessExpressionSyntax memberAccess)
        {
            return TryRegisterMemberAccess(semanticModel, memberAccess, plan, addedMemberAccess, out rejectReason);
        }

        if (node is IdentifierNameSyntax or GenericNameSyntax)
        {
            return TryRegisterSimpleName(
                semanticModel,
                (SimpleNameSyntax)node,
                plan,
                addedMemberAccess,
                out rejectReason);
        }

        return false;
    }

    internal static bool TryRegisterObjectCreation(
        SemanticModel semanticModel,
        SyntaxNode node,
        out WorkerReason rejectReason)
    {
        rejectReason = null;
        ISymbol ctorSymbol = AccessibilityRules.BoundSymbolOrNull(semanticModel, node);
        if (ctorSymbol != null && AccessibilityRules.IsInaccessibleFromExternalAssembly(ctorSymbol))
        {
            rejectReason =
                WorkerReason.Of(HotReloadWorkerReasonCode.AccessorConstructorCallNoShape);
            return false;
        }

        return false;
    }

    internal static bool TryRegisterInitializerAssignment(
        SemanticModel semanticModel,
        AssignmentExpressionSyntax assignment,
        out WorkerReason rejectReason)
    {
        rejectReason = null;
        ISymbol initializerSymbol = AccessibilityRules.BoundSymbolOrNull(semanticModel, assignment.Left);
        bool inaccessibleWrite = initializerSymbol is IPropertySymbol initializerProperty
            ? AssignmentTargetRules.IsInitializerOutOfReach(initializerProperty, assignment)
            : initializerSymbol != null
                && AccessibilityRules.IsInaccessibleFromExternalAssembly(initializerSymbol);
        if (inaccessibleWrite)
        {
            rejectReason =
                WorkerReason.Of(HotReloadWorkerReasonCode.AccessorInitializerAssignmentNoShape);
            return false;
        }

        return false;
    }

    // The use is x[i], or the [i] of x?[i].
    internal static bool TryRegisterElementAccess(
        SemanticModel semanticModel,
        ExpressionSyntax elementAccess,
        out WorkerReason rejectReason)
    {
        rejectReason = null;
        // Assignment-left ElementAccess is owned by the assignment branch (write context).
        if (AssignmentTargetRules.AssignmentTargetedBy(elementAccess) != null)
        {
            return false;
        }

        ISymbol symbol = AccessibilityRules.BoundSymbolOrNull(semanticModel, elementAccess);
        if (symbol is IPropertySymbol indexer && indexer.IsIndexer)
        {
            if (AssignmentTargetRules.IsDeconstructedThroughSetter(indexer, elementAccess))
            {
                return AccessorPropertyWriteRules.TryRegisterDeconstructedPropertyWrite(indexer, out rejectReason);
            }

            // Any other ElementAccess calls only the getter: a read, or a deconstruction into a
            // ref-returning indexer, which writes through the reference the getter returns.
            if (AccessibilityRules.IsInaccessibleAccessor(indexer.GetMethod))
            {
                rejectReason =
                    WorkerReason.Of(HotReloadWorkerReasonCode.AccessorIndexerNoShape);
                return false;
            }
        }
        else if (symbol != null && AccessibilityRules.IsInaccessibleFromExternalAssembly(symbol))
        {
            rejectReason = WorkerReason.Of(HotReloadWorkerReasonCode.AccessorIndexerNoShape);
            return false;
        }

        return false;
    }

    internal static bool TryRegisterMemberBinding(
        SemanticModel semanticModel,
        MemberBindingExpressionSyntax memberBinding,
        out WorkerReason rejectReason)
    {
        rejectReason = null;
        ISymbol bound = semanticModel.GetSymbolInfo(memberBinding.Name).Symbol;
        if (bound != null
            && bound is not INamespaceSymbol
            && bound is not ITypeSymbol
            && IsInaccessibleBindingTarget(bound))
        {
            rejectReason =
                WorkerReason.Of(HotReloadWorkerReasonCode.AccessorConditionalAccessNoShape);
            return false;
        }

        return false;
    }

    internal static bool TryRegisterMemberAccess(
        SemanticModel semanticModel,
        MemberAccessExpressionSyntax memberAccess,
        AccessorPlan plan,
        AddedMemberAccessLookup addedMemberAccess,
        out WorkerReason rejectReason)
    {
        rejectReason = null;
        // Method-group invocation targets are owned by the invocation branch; delegate-typed
        // field invokes (`this._cb()` / `other._cb()`) register as field reads here.
        if (memberAccess.Parent is InvocationExpressionSyntax parentInvocation
            && parentInvocation.Expression == memberAccess)
        {
            // Why the bound symbol: a call into a static class seen twice binds to no symbol, and
            // the method would otherwise be taken for a method group here.
            ISymbol invocationTarget = AccessibilityRules.BoundSymbolOrNull(semanticModel, memberAccess)
                ?? semanticModel.GetSymbolInfo(memberAccess.Name).Symbol;
            if (invocationTarget is IMethodSymbol)
            {
                return false;
            }
        }

        if (AssignmentTargetRules.AssignmentTargetedBy(memberAccess) != null)
        {
            return false;
        }

        bool registered = TryRegisterUseOutsideAssignment(
            semanticModel,
            memberAccess,
            AccessibilityRules.BoundSymbolOrNull(semanticModel, memberAccess)
            ?? semanticModel.GetSymbolInfo(memberAccess.Name).Symbol,
            plan,
            addedMemberAccess,
            out rejectReason);

        // Why refuse: the receiver of 'x?.A.B' is '.A', which stands for nothing outside the
        // conditional access, so it cannot be handed to an accessor.
        if (registered && AddedCallSiteGuard.IsConditionalAccessReceiverSpine(memberAccess.Expression))
        {
            rejectReason = WorkerReason.Of(HotReloadWorkerReasonCode.AccessorConditionalAccessNoShape);
            return false;
        }

        return registered;
    }

    internal static bool TryRegisterSimpleName(
        SemanticModel semanticModel,
        SimpleNameSyntax name,
        AccessorPlan plan,
        AddedMemberAccessLookup addedMemberAccess,
        out WorkerReason rejectReason)
    {
        rejectReason = null;
        if (AccessorEligibility.IsNameHandledByParent(name))
        {
            return false;
        }

        if (AssignmentTargetRules.AssignmentTargetedBy(name) != null)
        {
            return false;
        }

        // Why the bound symbol: a method group converted to a delegate type over a BCL type a
        // referenced assembly also declares internally ('Func<Memory<int>, int> f = M;') binds to
        // no symbol when accessibility is ignored, and a private method would be let through.
        ISymbol symbol = AccessibilityRules.BoundSymbolOrNull(semanticModel, name);

        // Method-group invocation targets are owned by the invocation branch; delegate-typed
        // field invokes (`_cb()`) register as field reads here.
        if (name.Parent is InvocationExpressionSyntax parentInvocation
            && parentInvocation.Expression == name
            && symbol is IMethodSymbol)
        {
            return false;
        }

        return TryRegisterUseOutsideAssignment(
            semanticModel,
            name,
            symbol,
            plan,
            addedMemberAccess,
            out rejectReason);
    }

    // A property a deconstruction sets through its setter is a write; every other use outside an
    // assignment left side calls the getter as a read does, including a deconstruction into a
    // ref-returning property, which writes through the reference the getter returns. Why a field
    // element stays with the reads: its ref accessor is assignable, so the deconstruction writes
    // through it.
    private static bool TryRegisterUseOutsideAssignment(
        SemanticModel semanticModel,
        ExpressionSyntax site,
        ISymbol symbol,
        AccessorPlan plan,
        AddedMemberAccessLookup addedMemberAccess,
        out WorkerReason rejectReason)
    {
        rejectReason = FindFieldReferenceAcrossAwaitReasonOrNull(semanticModel, site, symbol as IFieldSymbol);
        if (rejectReason != null)
        {
            return false;
        }

        if (symbol is IPropertySymbol propertySymbol
            && AssignmentTargetRules.IsDeconstructedThroughSetter(propertySymbol, site))
        {
            return AccessorPropertyWriteRules.TryRegisterDeconstructedPropertyWrite(propertySymbol, out rejectReason);
        }

        return AccessorReadRegistrar.TryRegisterPropertyOrFieldRead(
            symbol,
            plan,
            addedMemberAccess,
            EventAccessorRules.FindHandlerAssignmentKind(site),
            out rejectReason);
    }

    // Why at field registration and not per callee: every use of an inaccessible field becomes a call
    // returning a reference, whatever the field is passed to, so the shape is the field's own.
    private static WorkerReason FindFieldReferenceAcrossAwaitReasonOrNull(
        SemanticModel semanticModel,
        ExpressionSyntax site,
        IFieldSymbol fieldSymbol)
    {
        if (fieldSymbol == null
            || fieldSymbol.IsConst
            || !AccessibilityRules.IsInaccessibleFromExternalAssembly(fieldSymbol)
            || !FieldReferenceAwaitRules.IsHeldAcrossLaterAwait(semanticModel, site))
        {
            return null;
        }

        return WorkerReason.Of(HotReloadWorkerReasonCode.AccessorFieldReferenceAcrossAwaitNoShape, fieldSymbol.Name);
    }

    internal static bool IsInaccessibleBindingTarget(ISymbol bound)
    {
        // Member binding only appears in read/invoke contexts (x?.P = v is not valid C#).
        if (bound is IPropertySymbol propertySymbol)
        {
            return AccessibilityRules.IsInaccessibleAccessor(propertySymbol.GetMethod);
        }

        return AccessibilityRules.IsInaccessibleFromExternalAssembly(bound);
    }

    internal static bool TryRegisterAssignment(
        SemanticModel semanticModel,
        AssignmentExpressionSyntax assignment,
        AccessorPlan plan,
        AddedMemberAccessLookup addedMemberAccess,
        out WorkerReason rejectReason)
    {
        rejectReason = null;
        ISymbol leftSymbol = AccessibilityRules.BoundSymbolOrNull(semanticModel, assignment.Left);
        if (leftSymbol is IFieldSymbol fieldSymbol)
        {
            if (!AccessibilityRules.IsInaccessibleFromExternalAssembly(fieldSymbol))
            {
                return false;
            }

            if (fieldSymbol.IsConst)
            {
                return true;
            }

            if (AccessibilityRules.NeedsStructInstanceReceiver(fieldSymbol))
            {
                rejectReason = WorkerReason.Of(HotReloadWorkerReasonCode.AccessorStructMemberNoShape);
                return false;
            }

            rejectReason = FindFieldReferenceAcrossAwaitReasonOrNull(semanticModel, assignment.Left, fieldSymbol);
            if (rejectReason != null)
            {
                return false;
            }

            plan.GetOrAddField(fieldSymbol);
            return true;
        }

        if (leftSymbol is IPropertySymbol propertySymbol)
        {
            return AccessorPropertyWriteRules.TryRegisterPropertyWrite(
                semanticModel,
                assignment,
                propertySymbol,
                plan,
                addedMemberAccess,
                out rejectReason);
        }

        if (leftSymbol is IEventSymbol eventSymbol)
        {
            return TryRegisterEventAssignment(assignment, eventSymbol, plan, addedMemberAccess, out rejectReason);
        }

        return false;
    }

    private static bool TryRegisterEventAssignment(
        AssignmentExpressionSyntax assignment,
        IEventSymbol eventSymbol,
        AccessorPlan plan,
        AddedMemberAccessLookup addedMemberAccess,
        out WorkerReason rejectReason)
    {
        rejectReason = null;
        // An added event the store keeps is written through the store, never a backing field.
        if (addedMemberAccess != null && addedMemberAccess.IsStoreBackedEvent(eventSymbol))
        {
            return false;
        }

        IMethodSymbol unreachableAccessor =
            EventAccessorRules.FindUnreachableSubscriptionAccessorOrNull(assignment, eventSymbol);
        bool isSubscription = EventAccessorRules.IsSubscriptionAssignment(assignment);
        if (isSubscription && unreachableAccessor == null)
        {
            // The shim can keep this += or -= as written.
            return false;
        }

        if (!isSubscription && !EventAccessorRules.IsBackingFieldWrite(assignment))
        {
            rejectReason = WorkerReason.Of(HotReloadWorkerReasonCode.AccessorEventCompoundAssignmentNoShape);
            return false;
        }

        // Why: neither the backing field nor an accessor of a struct instance can be bound.
        if (AccessibilityRules.NeedsStructInstanceReceiver(eventSymbol))
        {
            rejectReason = WorkerReason.Of(HotReloadWorkerReasonCode.AccessorStructMemberNoShape);
            return false;
        }

        if (isSubscription)
        {
            plan.GetOrAddMethod(unreachableAccessor);
            return true;
        }

        plan.GetOrAddEventBackingField(eventSymbol);
        return true;
    }
}
