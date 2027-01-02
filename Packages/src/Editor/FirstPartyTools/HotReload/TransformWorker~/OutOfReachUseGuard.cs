using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using io.github.hatayama.UnityCliLoop.FirstPartyTools;

/// <summary>
/// Finds where code that runs in another assembly uses what it cannot reach there, and no accessor can
/// stand for. One is a member that the edit makes visible: the edited source says that it is within
/// reach, while the running one keeps the visibility of the last compile. The other is an operator or a
/// conversion of a type that is not visible.
/// </summary>
internal static class OutOfReachUseGuard
{
    /// <summary>
    /// The reason to skip code that uses such a member in another assembly, or null when it does not.
    /// </summary>
    /// <param name="runsElsewhereAsAWhole">
    /// Whether all of the code runs in another assembly, or only its closures.
    /// </param>
    /// <param name="conditionalCalls">Tells the calls of the code that the compiler leaves out.</param>
    internal static WorkerReason FindSkipReasonOrNull(
        SemanticModel semanticModel,
        SyntaxNode code,
        bool runsElsewhereAsAWhole,
        AddedEventLookup compiledTypes,
        ConditionalCalls conditionalCalls)
    {
        return (runsElsewhereAsAWhole ? new[] { code } : FindLambdaParts(code))
            .SelectMany(conditionalCalls.FindNodesThatRun)
            .Where(node => !NameofRules.IsInsideNameofArgument(node))
            .Select(node => FindReasonAtOrNull(semanticModel, node, compiledTypes))
            .FirstOrDefault(reason => reason != null);
    }

    // Why not the whole of a query, as where accessors are asked for: the code around it runs the rest,
    // and can use there what is out of reach for its lambdas. One that is all that a lambda returns runs
    // in that lambda.
    private static IEnumerable<SyntaxNode> FindLambdaParts(SyntaxNode code)
    {
        return MethodTransformDecider.FindClosureBodies(code).SelectMany(
            body => body is QueryExpressionSyntax { Parent: not AnonymousFunctionExpressionSyntax } query
                ? QueryLambdaParts.Find(query)
                : new[] { body });
    }

    private static WorkerReason FindReasonAtOrNull(
        SemanticModel semanticModel,
        SyntaxNode node,
        AddedEventLookup compiledTypes)
    {
        IMethodSymbol[] operators = OperatorCallTargets.FindCalledOperators(semanticModel, node).ToArray();
        IMethodSymbol hidden = operators.FirstOrDefault(AccessibilityRules.IsInaccessibleFromExternalAssembly);
        if (hidden != null)
        {
            return WorkerReason.Of(
                HotReloadWorkerReasonCode.MethodTransformHiddenOperatorUse,
                hidden.ContainingType.ToDisplayString());
        }

        ISymbol widened = MembersNamedAt(semanticModel, node)
            .Where(member => member != null)
            .Concat(ImplicitCallTargets.FindCalledMethods(semanticModel, node))
            .Concat(operators)
            .Select(member => FindWidenedOrNull(member, compiledTypes))
            .FirstOrDefault(symbol => symbol != null);
        return widened == null
            ? null
            : WorkerReason.Of(HotReloadWorkerReasonCode.MethodTransformWidenedMemberUse, widened.ToDisplayString());
    }

    // What of the symbol that the node names it calls: the running accessors have a visibility each,
    // a constant is written into the body by the compiler, and an event is reached through its backing
    // field unless it is subscribed to. Why no type: the Editor's Mono runtime checks the members that
    // code uses, with the type that declares them, but not a type that it only names, as in a cast,
    // a typeof or a type argument (measured).
    internal static IEnumerable<ISymbol> MembersNamedAt(SemanticModel semanticModel, SyntaxNode node)
    {
        if (!CanMeanAMember(node))
        {
            return Enumerable.Empty<ISymbol>();
        }

        SyntaxNode access = AssignmentTargetRules.AccessedExpression(node);
        // Why this binding: it gives the compiled copy of an extension method whose class the edit
        // makes public, and an accessor already stands for that one.
        switch (AccessibilityRules.BoundSymbolOrNull(semanticModel, node))
        {
            case IFieldSymbol { IsConst: false } field:
                return new[] { field };
            case IMethodSymbol method when method.MethodKind != MethodKind.LocalFunction:
                return new[] { AccessibilityRules.UnreducedMethod(method) };
            case IPropertySymbol property:
                (bool reads, bool writes) = AssignmentTargetRules.AccessorsCalledBy(access);
                return new[]
                {
                    reads ? property.GetMethod : null,
                    writes ? AssignmentTargetRules.AccessorCalledByWrite(property) : null
                };
            case IEventSymbol eventSymbol:
                AssignmentExpressionSyntax assignment = AssignmentTargetRules.AssignmentTargetedBy(access);
                return assignment != null && EventAccessorRules.IsSubscriptionAssignment(assignment)
                    ? new[] { eventSymbol }
                    : Enumerable.Empty<ISymbol>();
            default:
                return Enumerable.Empty<ISymbol>();
        }
    }

    // Why invocations as well: 'call()' on a delegate names its Invoke nowhere.
    private static bool CanMeanAMember(SyntaxNode node)
    {
        return node is SimpleNameSyntax
            or InvocationExpressionSyntax
            or ElementAccessExpressionSyntax
            or ElementBindingExpressionSyntax
            or ImplicitElementAccessSyntax
            or BaseObjectCreationExpressionSyntax;
    }

    // The member, or its type when that is what the edit made visible, as the edited source declares
    // it. Why not without a running member: one that the edit adds runs in the patch itself.
    private static ISymbol FindWidenedOrNull(ISymbol used, AddedEventLookup compiledTypes)
    {
        ISymbol edited = used.OriginalDefinition;
        if (edited.ContainingType == null || AccessibilityRules.IsInaccessibleFromExternalAssembly(edited))
        {
            return null;
        }

        INamedTypeSymbol compiledType = compiledTypes.FindCompiledDeclaringTypeOrNull(edited.ContainingType);
        ISymbol running = compiledType == null
            ? null
            : CompiledMemberMatcher.FindRunningMemberOrNull(compiledType, edited);
        if (running == null)
        {
            return null;
        }

        if (AccessibilityRules.IsInaccessibleFromExternalAssembly(compiledType))
        {
            return edited.ContainingType;
        }

        return AccessibilityRules.IsInaccessibleFromExternalAssembly(running)
            ? (edited as IMethodSymbol)?.AssociatedSymbol ?? edited
            : null;
    }
}
