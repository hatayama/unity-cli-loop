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

internal static class MethodTransformDecider
{
    // methodDeclaration may be null for property getters (bodyNode must still be in the bound tree).
    internal static MethodTransformDecision DecideMethodTransform(
        TypeDeclarationSyntax typeDeclaration,
        INamedTypeSymbol typeSymbol,
        MethodDeclarationSyntax methodDeclaration,
        IMethodSymbol methodSymbol,
        SyntaxNode bodyNode,
        SemanticModel semanticModel,
        INamedTypeSymbol compiledType,
        AddedMemberAccessLookup addedMemberAccess,
        AddedEventLookup addedEvents,
        PartialTypeParts partialTypeParts,
        IAssemblySymbol targetAssembly,
        PatchBindingCompilation patchBinding)
    {
        WorkerReason hardSkip = EvaluateHardSkipReason(
            typeDeclaration,
            typeSymbol,
            methodDeclaration,
            methodSymbol,
            bodyNode,
            semanticModel,
            partialTypeParts);
        if (hardSkip != null)
        {
            return MethodTransformDecision.Skip(hardSkip);
        }

        if (bodyNode == null)
        {
            return MethodTransformDecision.Skip(WorkerReason.Of(HotReloadWorkerReasonCode.MethodTransformNoBody));
        }

        // Why before the checks on members the edit adds: the method is not in the compiled assembly,
        // so they would take it for one of those.
        WorkerReason unimplementedCall = UnimplementedPartialCallGuard.FindSkipReasonOrNull(
            semanticModel,
            bodyNode,
            addedEvents,
            partialTypeParts);
        if (unimplementedCall != null)
        {
            return MethodTransformDecision.Skip(unimplementedCall);
        }

        // Why before the shape decision: the patch resolves the member differently in its own
        // statements too, where no accessor rewrite is asked, and a closure would throw for it.
        ConditionalCalls conditionalCalls = new ConditionalCalls(semanticModel, patchBinding);
        SyntaxNode[] nodesThatRun = conditionalCalls.FindNodesThatRun(bodyNode).ToArray();
        HiddenMemberPick hiddenPick = HiddenMemberPickGuard.FindOrNull(semanticModel, nodesThatRun, targetAssembly, patchBinding);
        if (hiddenPick != null && !hiddenPick.UseReachesNoMember)
        {
            return MethodTransformDecision.Skip(hiddenPick.Reason);
        }

        WorkerReason compiledCopyUse = CompiledCopyUseGuard.FindSkipReasonOrNull(
            nodesThatRun,
            semanticModel,
            targetAssembly);
        if (compiledCopyUse != null)
        {
            return MethodTransformDecision.Skip(compiledCopyUse);
        }

        MethodTransformDecision decision = DecideAfterHiddenMemberCheck(
            typeSymbol,
            methodDeclaration,
            methodSymbol,
            bodyNode,
            semanticModel,
            compiledType,
            addedMemberAccess,
            addedEvents,
            targetAssembly,
            conditionalCalls);

        // Why the shape is still decided for a use Unity's compiler rejects: the unresolved-name check
        // that may explain the skip better reads it, and the body stays skipped either way.
        return hiddenPick == null
            ? decision
            : MethodTransformDecision.SkipUnlessUnresolvedNameExplains(hiddenPick.Reason, decision);
    }

    private static MethodTransformDecision DecideAfterHiddenMemberCheck(
        INamedTypeSymbol typeSymbol,
        MethodDeclarationSyntax methodDeclaration,
        IMethodSymbol methodSymbol,
        SyntaxNode bodyNode,
        SemanticModel semanticModel,
        INamedTypeSymbol compiledType,
        AddedMemberAccessLookup addedMemberAccess,
        AddedEventLookup addedEvents,
        IAssemblySymbol targetAssembly,
        ConditionalCalls conditionalCalls)
    {
        WorkerReason baseCallSkip = BaseCallRules.EvaluateSkipReason(
            methodDeclaration,
            typeSymbol,
            bodyNode,
            semanticModel,
            compiledType);
        if (baseCallSkip != null)
        {
            return MethodTransformDecision.Skip(baseCallSkip);
        }

        MethodTransformDecision decision = DecideBodyShapeWithinReach(
            typeSymbol,
            methodDeclaration,
            methodSymbol,
            bodyNode,
            semanticModel,
            compiledType,
            addedMemberAccess,
            addedEvents,
            targetAssembly,
            conditionalCalls);
        // Why: a delegating shim runs in the shim assembly, where a base call cannot be redirected.
        if (decision.SkipReason == null && decision.UsesDelegation && ContainsBaseExpression(bodyNode))
        {
            return MethodTransformDecision.Skip(
                WorkerReason.Of(HotReloadWorkerReasonCode.MethodTransformBaseCallOutsideOwnStatements));
        }

        return decision;
    }

    // Why after the shape decision: it tells whether the whole body runs in the shim assembly, or only
    // its closures do.
    private static MethodTransformDecision DecideBodyShapeWithinReach(
        INamedTypeSymbol typeSymbol,
        MethodDeclarationSyntax methodDeclaration,
        IMethodSymbol methodSymbol,
        SyntaxNode bodyNode,
        SemanticModel semanticModel,
        INamedTypeSymbol compiledType,
        AddedMemberAccessLookup addedMemberAccess,
        AddedEventLookup addedEvents,
        IAssemblySymbol targetAssembly,
        ConditionalCalls conditionalCalls)
    {
        MethodTransformDecision decision = DecideBodyShape(
            typeSymbol,
            methodDeclaration,
            methodSymbol,
            bodyNode,
            semanticModel,
            compiledType,
            addedMemberAccess,
            addedEvents,
            targetAssembly);
        if (decision.SkipReason != null)
        {
            return decision;
        }

        bool runsElsewhereAsAWhole = decision.UsesDelegation || IsAsyncOrIterator(methodDeclaration, bodyNode);
        WorkerReason outOfReachReason = OutOfReachUseGuard.FindSkipReasonOrNull(
            semanticModel,
            bodyNode,
            runsElsewhereAsAWhole,
            addedEvents,
            conditionalCalls);
        return outOfReachReason == null ? decision : MethodTransformDecision.Skip(outOfReachReason);
    }

    // Picks transplant, closure-scoped accessors, delegation, or an access skip for a body that
    // passed the hard-skip and base-use checks.
    private static MethodTransformDecision DecideBodyShape(
        INamedTypeSymbol typeSymbol,
        MethodDeclarationSyntax methodDeclaration,
        IMethodSymbol methodSymbol,
        SyntaxNode bodyNode,
        SemanticModel semanticModel,
        INamedTypeSymbol compiledType,
        AddedMemberAccessLookup addedMemberAccess,
        AddedEventLookup addedEvents,
        IAssemblySymbol targetAssembly)
    {
        WorkerReason eventUseReason = EventAccessorRules.EvaluateEventUseSkipReason(
            bodyNode,
            semanticModel,
            compiledType,
            addedEvents);
        if (eventUseReason != null)
        {
            return MethodTransformDecision.Skip(eventUseReason);
        }

        List<SyntaxNode> closures = FindClosureBodies(bodyNode);
        bool closureInaccessible = InaccessibleAccessScanner.SubtreeHasInaccessibleMemberAccess(semanticModel, closures);
        bool isAsyncOrIterator = IsAsyncOrIterator(methodDeclaration, bodyNode);
        bool asyncIteratorInaccessible = isAsyncOrIterator
            && InaccessibleAccessScanner.SubtreeHasInaccessibleMemberAccess(semanticModel, new[] { bodyNode });
        // Why delegation is forced: a transplanted shim body still has to compile as C#, and C#
        // rejects raising or reading an event outside its declaring type whatever its visibility.
        bool eventAccessorsRequired = EventAccessorRules.BodyRequiresEventAccessors(bodyNode, semanticModel, addedEvents);

        if (!closureInaccessible && !asyncIteratorInaccessible && !eventAccessorsRequired)
        {
            return MethodTransformDecision.Transplant();
        }

        // Why only ordinary methods: the getter paths pass no declaration and keep the whole-body
        // rewrite, and an added method is decided again over its whole body afterwards.
        if (closureInaccessible && !asyncIteratorInaccessible && !eventAccessorsRequired && methodDeclaration != null)
        {
            return DecideClosureScopedTransform(
                semanticModel,
                methodSymbol,
                typeSymbol,
                bodyNode,
                addedMemberAccess,
                targetAssembly);
        }

        return DecideWholeBodyTransform(
            semanticModel,
            methodSymbol,
            typeSymbol,
            bodyNode,
            addedMemberAccess,
            closureInaccessible,
            asyncIteratorInaccessible,
            eventAccessorsRequired,
            targetAssembly);
    }

    // Async and iterator state machines, event accessors, getters, and added methods JIT the whole
    // shim body normally, so every inaccessible access in it goes through an accessor.
    private static MethodTransformDecision DecideWholeBodyTransform(
        SemanticModel semanticModel,
        IMethodSymbol methodSymbol,
        INamedTypeSymbol typeSymbol,
        SyntaxNode bodyNode,
        AddedMemberAccessLookup addedMemberAccess,
        bool closureInaccessible,
        bool asyncIteratorInaccessible,
        bool eventAccessorsRequired,
        IAssemblySymbol targetAssembly)
    {
        // Condition (a): only the private-access skip reasons are eligible for accessor rewrite.
        HotReloadWorkerReasonCode? rescuableSkipCode =
            BuildAccessorRescueReason(closureInaccessible, asyncIteratorInaccessible);

        if (!AccessorEligibility.TryBuildPlan(
                semanticModel,
                methodSymbol,
                typeSymbol,
                bodyNode,
                addedMemberAccess,
                null,
                targetAssembly,
                out AccessorPlan feasibilityPlan,
                out WorkerReason accessorRejectReason))
        {
            return MethodTransformDecision.Skip(
                WorkerReason.Composite(
                    rescuableSkipCode ?? HotReloadWorkerReasonCode.EventAccessorRewriteUnavailable,
                    accessorRejectReason));
        }

        // Safety net: detection said "needs accessors" but eligibility found nothing to rewrite
        // (e.g. local-function-only async body). Transplant is correct — the body is unchanged.
        if (feasibilityPlan.Entries.Count == 0 && !eventAccessorsRequired)
        {
            return MethodTransformDecision.Transplant();
        }

        return MethodTransformDecision.Delegation();
    }

    // Only the closures JIT normally, so a transplanted body keeps its own private accesses and
    // rewrites just the ones inside them; a method group outside stays the delegate compiled
    // code subscribes and removes.
    private static MethodTransformDecision DecideClosureScopedTransform(
        SemanticModel semanticModel,
        IMethodSymbol methodSymbol,
        INamedTypeSymbol typeSymbol,
        SyntaxNode bodyNode,
        AddedMemberAccessLookup addedMemberAccess,
        IAssemblySymbol targetAssembly)
    {
        if (!AccessorEligibility.TryBuildPlan(
                semanticModel,
                methodSymbol,
                typeSymbol,
                bodyNode,
                addedMemberAccess,
                FindClosureBodies(bodyNode),
                targetAssembly,
                out AccessorPlan closurePlan,
                out WorkerReason accessorRejectReason))
        {
            return MethodTransformDecision.Skip(
                WorkerReason.Composite(
                    HotReloadWorkerReasonCode.MethodTransformClosureInaccessibleAccess,
                    accessorRejectReason));
        }

        if (closurePlan.Entries.Count == 0)
        {
            return MethodTransformDecision.Transplant();
        }

        return MethodTransformDecision.TransplantWithClosureAccessors();
    }

    // Null when the body needs accessors only for its event uses: there is no skip to rescue.
    private static HotReloadWorkerReasonCode? BuildAccessorRescueReason(
        bool closureInaccessible,
        bool asyncIteratorInaccessible)
    {
        if (closureInaccessible)
        {
            return HotReloadWorkerReasonCode.MethodTransformClosureInaccessibleAccess;
        }

        if (asyncIteratorInaccessible)
        {
            return HotReloadWorkerReasonCode.MethodTransformAsyncIteratorInaccessibleAccess;
        }

        return null;
    }

    internal static WorkerReason EvaluateHardSkipReason(
        TypeDeclarationSyntax typeDeclaration,
        INamedTypeSymbol typeSymbol,
        MethodDeclarationSyntax methodDeclaration,
        IMethodSymbol methodSymbol,
        SyntaxNode bodyNode,
        SemanticModel semanticModel,
        PartialTypeParts partialTypeParts)
    {
        // Why only an untrusted part skips: the loader put every trusted part into the binding,
        // so the type is complete unless a part changed after the last compile, or could not be checked.
        WorkerReason untrustedPart = partialTypeParts.FindUntrustedOtherPartReasonOrNull(typeDeclaration);
        if (untrustedPart != null)
        {
            return untrustedPart;
        }

        if (typeSymbol.TypeKind == TypeKind.Struct || typeSymbol.IsValueType)
        {
            return WorkerReason.Of(HotReloadWorkerReasonCode.MethodTransformStructHost);
        }

        bool hasTypeParameters = methodDeclaration != null && methodDeclaration.TypeParameterList != null;
        if (typeSymbol.IsGenericType || methodSymbol.IsGenericMethod || hasTypeParameters)
        {
            return WorkerReason.Of(HotReloadWorkerReasonCode.MethodTransformGenericMethodOrType);
        }

        // Why only with a body: a bodyless member keeps its own no-body reason, and patches are
        // compiled without unsafe code, so a body that needs it would fail the whole file's compile.
        if (bodyNode != null && UnsafeContextRules.NeedsUnsafeContext(methodSymbol, bodyNode, semanticModel))
        {
            return WorkerReason.Of(HotReloadWorkerReasonCode.MethodTransformUnsafeCode);
        }

        return null;
    }

    internal static bool ContainsBaseExpression(SyntaxNode bodyNode)
    {
        return bodyNode.DescendantNodes().OfType<BaseExpressionSyntax>().Any();
    }

    internal static bool IsAsyncOrIterator(MethodDeclarationSyntax methodDeclaration, SyntaxNode bodyNode)
    {
        if (methodDeclaration != null
            && methodDeclaration.Modifiers.Any(static modifier => modifier.IsKind(SyntaxKind.AsyncKeyword)))
        {
            return true;
        }

        // Yields inside local functions do not make the outer method an iterator.
        foreach (YieldStatementSyntax yieldStatement in bodyNode.DescendantNodes().OfType<YieldStatementSyntax>())
        {
            if (!IsInsideLocalFunction(yieldStatement, bodyNode))
            {
                return true;
            }
        }

        return false;
    }

    internal static bool IsInsideLocalFunction(SyntaxNode node, SyntaxNode stopAt)
    {
        for (SyntaxNode current = node.Parent; current != null && current != stopAt; current = current.Parent)
        {
            if (current is LocalFunctionStatementSyntax)
            {
                return true;
            }
        }

        return false;
    }

    internal static List<SyntaxNode> FindClosureBodies(SyntaxNode bodyNode)
    {
        List<SyntaxNode> bodies = new List<SyntaxNode>();
        foreach (SyntaxNode node in bodyNode.DescendantNodes())
        {
            if (node is SimpleLambdaExpressionSyntax simpleLambda)
            {
                bodies.Add(simpleLambda.Body);
            }
            else if (node is ParenthesizedLambdaExpressionSyntax parenthesizedLambda)
            {
                bodies.Add(parenthesizedLambda.Body);
            }
            else if (node is AnonymousMethodExpressionSyntax anonymousMethod && anonymousMethod.Body != null)
            {
                bodies.Add(anonymousMethod.Body);
            }
            else if (node is LocalFunctionStatementSyntax localFunction)
            {
                SyntaxNode localBody = (SyntaxNode)localFunction.Body ?? localFunction.ExpressionBody;
                if (localBody != null)
                {
                    bodies.Add(localBody);
                }
            }
            else if (node is QueryExpressionSyntax queryExpression)
            {
                // Query clauses compile to display-class methods that JIT normally; treat the
                // whole query (including the source expression) as a closure body.
                bodies.Add(queryExpression);
            }
        }

        return bodies;
    }
}
