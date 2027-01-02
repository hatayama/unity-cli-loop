using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using io.github.hatayama.UnityCliLoop.FirstPartyTools;

/// <summary>
/// Decides what the rules for every method leave open for one that the edit adds: whether it can be
/// added at all, and how its body, all of which runs in the shim assembly, reaches its members.
/// </summary>
internal static class AddedMethodTransformRules
{
    // Why name the compiled types: when the body fails because a compiled API still takes the
    // compiled copy of a type this run declares, passing the API's file as well is a recovery
    // short of a compile, and only the declaring types tell the reader which file that is.
    private static WorkerReason DescribeUnboundBody(
        SemanticModel semanticModel,
        SyntaxNode methodBodyNode,
        Diagnostic bindingError,
        IntroducedTypeArtifactMap artifactMap,
        IAssemblySymbol targetAssembly,
        IReadOnlyDictionary<SyntaxTree, string> projectRelativePathsByBindingTree,
        PartialTypeParts partialTypeParts)
    {
        string diagnosticText = bindingError.Id + ": " + bindingError.GetMessage(CultureInfo.InvariantCulture);
        CompiledSignatureSplit split = CompiledSignatureSplitCollector.Collect(
            semanticModel,
            methodBodyNode,
            AddedMemberBindingGuard.FindBindingErrorSpans(semanticModel, methodBodyNode),
            artifactMap,
            targetAssembly,
            projectRelativePathsByBindingTree,
            partialTypeParts);
        // Checked first: a compile clears this split and any other one, while the advice to
        // pass a file would leave this one in place.
        if (split.ArtifactHostMetadataNames.Count > 0)
        {
            WorkerReason artifactBoundReason = WorkerReason.NamingCompiledTypes(
                HotReloadWorkerReasonCode.AddedMethodCallsIntroducedMemberBoundToCompiledType,
                split.ArtifactBoundTypeMetadataNames.ToArray(),
                diagnosticText,
                QuoteNames(split.ArtifactHostMetadataNames),
                QuoteNames(split.ArtifactBoundTypeMetadataNames));
            artifactBoundReason.DeclaringFiles = split.ArtifactBoundDeclaringFiles.ToArray();
            return artifactBoundReason;
        }

        if (split.DeclaringTypeMetadataNames.Count == 0)
        {
            return WorkerReason.Of(HotReloadWorkerReasonCode.AddedMethodBodyUnbound, diagnosticText);
        }

        WorkerReason compiledSignatureReason = WorkerReason.NamingCompiledTypes(
            HotReloadWorkerReasonCode.AddedMethodBodyBindsCompiledSignature,
            split.DeclaringTypeMetadataNames.ToArray(),
            diagnosticText,
            QuoteNames(split.SplitTypeMetadataNames),
            QuoteNames(split.DeclaringTypeMetadataNames));
        // Why apart from the declaring files: the Editor places those from the compiled API's
        // debug data, while only this compilation knows which of the run's files built the split
        // type from source, which is the file a run can leave out instead.
        compiledSignatureReason.SplitSourceFiles = split.SplitSourceFiles.ToArray();
        return compiledSignatureReason;
    }

    private static string QuoteNames(List<string> names)
    {
        return "'" + string.Join("', '", names) + "'";
    }

    // Why a second plan pass: DecideMethodTransform only sets UsesDelegation for
    // async/iterator/closure bodies. An ordinary added method JIT-compiles in the
    // shim assembly, so inaccessible compiled members must take the same accessor
    // rewrite or be Skipped — Success plus a raw FieldAccessException is the FB bug.
    internal static MethodTransformDecision DecideAddedMethodAccessors(
        IMethodSymbol methodSymbol,
        INamedTypeSymbol typeSymbol,
        SyntaxNode methodBodyNode,
        SemanticModel semanticModel,
        MethodTransformDecision current,
        AddedMemberAccessLookup addedMemberAccess,
        AddedEventLookup addedEvents,
        WorkerSourceUnit sourceUnit,
        IAssemblySymbol targetAssembly)
    {
        // Checked before the delegation path: a closure that binds one private access still takes
        // that path, and an unbound call beside it would reach the shim unrewritten.
        Diagnostic bindingError = AddedMemberBindingGuard.FindFirstBindingError(semanticModel, methodBodyNode);
        if (bindingError != null)
        {
            return MethodTransformDecision.Skip(
                DescribeUnboundBody(
                    semanticModel,
                    methodBodyNode,
                    bindingError,
                    sourceUnit.ArtifactMap,
                    targetAssembly,
                    sourceUnit.RunProjectRelativePathsByBindingTree,
                    sourceUnit.PartialTypeParts));
        }

        // Checked before the delegation path too: a closure reaching the member through an accessor
        // would be applied on this reload and fail to bind on the next one that leaves its type alone.
        ISymbol retainedNonPublicMember = RetainedNonPublicMemberUseGuard.FindUse(
            semanticModel,
            methodBodyNode,
            typeSymbol,
            sourceUnit);
        if (retainedNonPublicMember != null)
        {
            return MethodTransformDecision.Skip(
                WorkerReason.Of(
                    HotReloadWorkerReasonCode.AddedMethodUsesIntroducedTypeNonPublicMember,
                    retainedNonPublicMember.ToDisplayString()));
        }

        // Checked without a binding error and before the delegation path: the worker binds an Index
        // or Range access through the implicit support, while the shim compile calls a non-public
        // indexer of a compiled type it cannot see, from every statement of an added method.
        IMethodSymbol hiddenIndexerAccessor = UnpassedExplicitIndexerLookup.FindFirstAccessorOrNull(
            semanticModel,
            methodBodyNode,
            targetAssembly);
        if (hiddenIndexerAccessor != null)
        {
            return MethodTransformDecision.Skip(
                WorkerReason.Composite(
                    HotReloadWorkerReasonCode.AddedMethodInaccessibleAccessNoRewrite,
                    WorkerReason.Of(
                        HotReloadWorkerReasonCode.AccessorImplicitCallNoShape,
                        ImplicitCallTargets.DisplayName(hiddenIndexerAccessor),
                        ImplicitCallTargets.IndexOrRangeConstruct)));
        }

        WorkerReason outOfReachReason = OutOfReachUseGuard.FindSkipReasonOrNull(
            semanticModel,
            methodBodyNode,
            runsElsewhereAsAWhole: true,
            addedEvents,
            sourceUnit.ConditionalCalls);
        if (outOfReachReason != null)
        {
            return MethodTransformDecision.Skip(outOfReachReason);
        }

        ISymbol hidingMember = UnpassedHidingMemberLookup.FindAll(semanticModel, sourceUnit.PatchBinding, methodBodyNode)
            .Select(found => found.Member)
            .FirstOrDefault();
        if (hidingMember != null)
        {
            return MethodTransformDecision.Skip(
                WorkerReason.Of(
                    HotReloadWorkerReasonCode.MethodTransformUnpassedInternalMemberOutOfReach,
                    UnpassedHidingMemberLookup.Evidence,
                    "'" + hidingMember.ContainingType.Name + "'",
                    UnpassedInternalMemberUse.DescribeMember(hidingMember)));
        }

        if (current.UsesDelegation)
        {
            return MethodTransformDecision.AddedMethod(true);
        }

        if (!InaccessibleAccessScanner.SubtreeHasInaccessibleMemberAccess(semanticModel, new[] { methodBodyNode }))
        {
            return MethodTransformDecision.AddedMethod(false);
        }

        if (!AccessorEligibility.TryBuildPlan(
                semanticModel,
                methodSymbol,
                typeSymbol,
                methodBodyNode,
                addedMemberAccess,
                null,
                targetAssembly,
                out AccessorPlan feasibilityPlan,
                out WorkerReason accessorRejectReason))
        {
            return MethodTransformDecision.Skip(
                DescribeAccessorPlanFailure(methodSymbol, typeSymbol, accessorRejectReason));
        }

        bool usesDelegation = feasibilityPlan.Entries.Count > 0;
        return MethodTransformDecision.AddedMethod(usesDelegation);
    }

    private static WorkerReason DescribeAccessorPlanFailure(
        IMethodSymbol methodSymbol,
        INamedTypeSymbol typeSymbol,
        WorkerReason accessorRejectReason)
    {
        // Why the accessor hint is dropped for these messages: hot reload never forwards them, so
        // no rewrite of the body would make the engine call the method, and following the hint
        // would only spend a reload on an added method nothing invokes.
        if (ShimMethodEmitter.IsUnityEngineMonoBehaviourDerived(typeSymbol)
            && HotReloadNotForwardedUnityMessageNames.Contains(methodSymbol.Name))
        {
            return WorkerReason.Of(
                HotReloadWorkerReasonCode.AddedMethodNotForwardedUnityMessageNeedsCompile,
                methodSymbol.Name);
        }

        return WorkerReason.Composite(
            HotReloadWorkerReasonCode.AddedMethodInaccessibleAccessNoRewrite,
            accessorRejectReason);
    }

    internal static WorkerReason EvaluateAddedMethodSkipReason(
        IMethodSymbol methodSymbol,
        MethodDeclarationSyntax methodDeclaration)
    {
        // Why first: a signature type that does not bind is what made the method miss its compiled
        // counterpart, so a generic or virtual reason would describe a method that may not be new.
        if (UnresolvedSignatureTypes.TryFindInSignature(methodSymbol, out ITypeSymbol unresolvedType))
        {
            return WorkerReason.Of(
                HotReloadWorkerReasonCode.AddedMethodSignatureTypeUnresolved,
                unresolvedType.ToDisplayString());
        }

        // Why refused: the compiled type's interface map has no slot for an implementation added
        // since the last compile, so nothing would dispatch to it.
        if (methodDeclaration != null && methodDeclaration.ExplicitInterfaceSpecifier != null)
        {
            return WorkerReason.Of(HotReloadWorkerReasonCode.MethodTransformExplicitInterfaceImplementation);
        }

        if (methodSymbol.IsAbstract || methodSymbol.IsVirtual || methodSymbol.IsOverride)
        {
            return WorkerReason.Of(HotReloadWorkerReasonCode.AddedMethodVirtualOrAbstract);
        }

        bool hasTypeParameters = methodDeclaration != null && methodDeclaration.TypeParameterList != null;
        if (methodSymbol.IsGenericMethod || hasTypeParameters)
        {
            return WorkerReason.Of(HotReloadWorkerReasonCode.AddedMethodGeneric);
        }

        return null;
    }
}
