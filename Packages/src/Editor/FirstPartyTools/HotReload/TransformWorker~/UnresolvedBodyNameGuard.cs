using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

/// <summary>
/// Skips an edited body that names something the worker cannot resolve, where emitting it would
/// break. On a partial type, a name no visible part declares is skipped instead of failing the
/// whole file in the shim compile: a part generated at compile time is invisible to the worker,
/// so the name may be perfectly valid. An internal member of a compiled type the run was not given
/// looks just as missing to the worker, on a partial or a plain type; a use of it the patched
/// method cannot reach is skipped with a reason that says why.
/// </summary>
internal static class UnresolvedBodyNameGuard
{
    // Why only these: other binding errors are expected (a compiled API still expects the
    // compiled copy of a type the run declares from source) and the shim compile settles
    // them. An unresolved name is what a missing part looks like, and it cannot compile in the
    // shim either, except for an internal member of a compiled type of the target assembly,
    // which the shim compile sees.
    private static readonly HashSet<string> UnresolvedNameDiagnosticIds =
        new HashSet<string>(StringComparer.Ordinal) { "CS0103", "CS1061", "CS0117", "CS0246" };

    /// <summary>
    /// The skip reason for the body, or null when every name in it the worker cannot resolve is an
    /// internal member the patched method can reach, or, on a plain type, is not such a member at
    /// all, which the shim compile settles as before.
    /// </summary>
    internal static WorkerReason DescribeSkipOrNull(
        TypeDeclarationSyntax typeDeclaration,
        SemanticModel semanticModel,
        SyntaxNode bodyNode,
        MethodDeclarationSyntax methodDeclarationOrNull,
        MethodTransformDecision decision,
        INamedTypeSymbol typeSymbol,
        IAssemblySymbol targetAssembly,
        PatchBindingCompilation patchBinding)
    {
        if (bodyNode == null)
        {
            return null;
        }

        bool isPartial = PartialTypeParts.IsPartialOrNestedInPartial(typeDeclaration);

        // Why every error and not the first: an internal member the patched method can reach says
        // nothing about the next error, which may be a name nothing declares.
        foreach (Diagnostic diagnostic in semanticModel.GetDiagnostics(bodyNode.Span))
        {
            if (diagnostic.Severity != DiagnosticSeverity.Error)
            {
                continue;
            }

            string diagnosticText = diagnostic.Id + ": " + diagnostic.GetMessage(CultureInfo.InvariantCulture);

            // Why before the name check: a call the compiler generates has no name in the source,
            // and the error its missing method raises varies with what else is in scope.
            WorkerReason implicitCallSkip = DescribeOutOfReachOrNull(
                UnpassedImplicitCallLookup.FindUseOrNull(
                    diagnostic,
                    semanticModel,
                    bodyNode,
                    methodDeclarationOrNull,
                    decision,
                    targetAssembly),
                isPartial,
                diagnosticText);
            if (implicitCallSkip != null)
            {
                return implicitCallSkip;
            }

            // Why apart from the missing-name IDs: a missing accessor is either an internal accessor
            // of a compiled member, or a genuine error the shim compile reports as before, never a
            // part the worker cannot see.
            if (UnpassedInternalAccessorLookup.IsMissingAccessorDiagnostic(diagnostic))
            {
                WorkerReason accessorCallSkip = DescribeOutOfReachOrNull(
                    UnpassedInternalAccessorLookup.FindOrNull(
                        diagnostic,
                        semanticModel,
                        bodyNode,
                        methodDeclarationOrNull,
                        decision,
                        targetAssembly),
                    isPartial,
                    diagnosticText);
                if (accessorCallSkip != null)
                {
                    return accessorCallSkip;
                }

                continue;
            }

            // Why apart from the missing-name IDs: a same-named public extension method turns the
            // missing internal extension into an inapplicable call, which on a partial type is still
            // not a part the worker cannot see, so one with no internal extension behind it goes on
            // to the shim compile as before.
            if (InapplicableCallName.IsInapplicableCallDiagnostic(diagnostic))
            {
                WorkerReason inapplicableCallSkip = DescribeOutOfReachOrNull(
                    UnpassedInternalMemberUse.FindOrNull(
                        diagnostic,
                        semanticModel,
                        bodyNode,
                        methodDeclarationOrNull,
                        decision,
                        typeSymbol,
                        targetAssembly,
                        patchBinding),
                    isPartial,
                    diagnosticText);
                if (inapplicableCallSkip != null)
                {
                    return inapplicableCallSkip;
                }

                continue;
            }

            if (!UnresolvedNameDiagnosticIds.Contains(diagnostic.Id))
            {
                continue;
            }

            UnpassedInternalMemberUse use = UnpassedInternalMemberUse.FindOrNull(
                diagnostic,
                semanticModel,
                bodyNode,
                methodDeclarationOrNull,
                decision,
                typeSymbol,
                targetAssembly,
                patchBinding);
            if (use == null)
            {
                if (isPartial)
                {
                    return WorkerReason.Of(HotReloadWorkerReasonCode.MethodTransformPartialBodyUnbound, diagnosticText);
                }

                // Why a plain type goes on: some of these names bind in the shim compile, such as an
                // internal member of another assembly that grants access through InternalsVisibleTo,
                // and such a body is patched and runs today. The shim compile reports the rest.
                continue;
            }

            if (IsWithinReach(use, isPartial))
            {
                continue;
            }

            return Describe(use, isPartial, diagnosticText);
        }

        // Why after the errors and without one: the worker binds such an access through the implicit
        // Index or Range support without an error, while the shim compile calls an indexer of the
        // compiled type that the worker's public-only import leaves out.
        foreach ((UnpassedInternalMemberUse hiddenIndexer, string evidence) in UnpassedExplicitIndexerLookup.FindAll(
            semanticModel,
            bodyNode,
            methodDeclarationOrNull,
            decision,
            targetAssembly))
        {
            if (!IsWithinReach(hiddenIndexer, isPartial))
            {
                return Describe(hiddenIndexer, isPartial, evidence);
            }
        }

        return FindHidingMemberReasonOrNull(semanticModel, bodyNode, methodDeclarationOrNull, decision, isPartial, patchBinding);
    }

    // Why last: where one of the checks above knows the use as well, its reason says more.
    private static WorkerReason FindHidingMemberReasonOrNull(
        SemanticModel semanticModel,
        SyntaxNode bodyNode,
        MethodDeclarationSyntax methodDeclarationOrNull,
        MethodTransformDecision decision,
        bool isPartial,
        PatchBindingCompilation patchBinding)
    {
        return UnpassedHidingMemberLookup.FindAll(semanticModel, patchBinding, bodyNode)
            .Select(found => DescribeOutOfReachOrNull(
                UnpassedInternalMemberUse.ForHidingMember(
                    found.Member,
                    found.Node,
                    bodyNode,
                    methodDeclarationOrNull,
                    decision,
                    semanticModel),
                isPartial,
                UnpassedHidingMemberLookup.Evidence))
            .FirstOrDefault(reason => reason != null);
    }

    // The skip reason for 'useOrNull' when there is such a use and the patched method cannot reach
    // it; null otherwise.
    private static WorkerReason DescribeOutOfReachOrNull(UnpassedInternalMemberUse useOrNull, bool isPartial, string diagnosticText)
    {
        return useOrNull != null && !IsWithinReach(useOrNull, isPartial)
            ? Describe(useOrNull, isPartial, diagnosticText)
            : null;
    }

    private static WorkerReason Describe(UnpassedInternalMemberUse use, bool isPartial, string diagnosticText)
    {
        return WorkerReason.Of(
            ChooseReasonCode(use, isPartial),
            diagnosticText,
            "'" + use.DeclaringType.Name + "'",
            use.MemberArgument);
    }

    // The reason whose last sentence names the change that brings this use within reach. Why only a
    // partial type checks the kind of a bare name: qualifying brings a partial type's use in only for
    // a field, a property or an invoked method, while a plain type emits a qualified method passed as
    // a delegate or a qualified event subscription as well, as IsWithinReach lets them through.
    private static HotReloadWorkerReasonCode ChooseReasonCode(UnpassedInternalMemberUse use, bool isPartial)
    {
        switch (use.Form)
        {
            case UnpassedInternalMemberUseForm.BareName:
                return !isPartial || use.IsOfAPatchableKind
                    ? HotReloadWorkerReasonCode.MethodTransformUnpassedInternalMemberBareName
                    : HotReloadWorkerReasonCode.MethodTransformUnpassedInternalMemberOutOfReach;
            case UnpassedInternalMemberUseForm.InsideClosure:
                return HotReloadWorkerReasonCode.MethodTransformUnpassedInternalMemberInsideClosure;
            case UnpassedInternalMemberUseForm.OutOfReach:
                return HotReloadWorkerReasonCode.MethodTransformUnpassedInternalMemberOutOfReach;
            default:
                Debug.Assert(false, "Unknown internal-member use form: " + use.Form);
                return HotReloadWorkerReasonCode.MethodTransformUnpassedInternalMemberOutOfReach;
        }
    }

    // Why the two rules differ: a partial type skips a body whose names do not resolve, and lets
    // through only the uses a run has shown to work in place. A plain type emits such a body, so
    // only the uses known to break are closed there: one that runs outside the patched method,
    // where the runtime checks access and the call throws, and a bare name, which reaches the shim
    // compile unqualified and fails the whole file. A method passed as a delegate, an event, and a
    // member named in an object initializer or a property pattern stay patched on a plain type,
    // as they were.
    private static bool IsWithinReach(UnpassedInternalMemberUse use, bool isPartial)
    {
        if (isPartial)
        {
            return use.CanBePatchedInPlace;
        }

        return !use.MayRunOutsideThePatchedMethod && !use.IsSimpleNameLookup;
    }
}
