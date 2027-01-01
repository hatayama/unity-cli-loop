using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using io.github.hatayama.UnityCliLoop.FirstPartyTools;

/// <summary>
/// Finds where code that runs in another assembly uses a member that the edit makes visible there.
/// The edited source says that the member is within reach, so no step asks for an accessor, while
/// the running member keeps the visibility of the last compile and refuses the use.
/// </summary>
internal static class WidenedMemberUseGuard
{
    /// <summary>
    /// The reason to skip code that uses such a member in another assembly, or null when it does not.
    /// </summary>
    /// <param name="runsElsewhereAsAWhole">
    /// Whether all of the code runs in another assembly, or only its closures.
    /// </param>
    internal static WorkerReason FindSkipReasonOrNull(
        SemanticModel semanticModel,
        SyntaxNode code,
        bool runsElsewhereAsAWhole,
        AddedEventLookup compiledTypes)
    {
        ISymbol widened = (runsElsewhereAsAWhole
                ? code.DescendantNodesAndSelf().SelectMany(node => MembersUsedAt(semanticModel, node))
                : MethodTransformDecider.FindClosureBodies(code)
                    .SelectMany(closure => MembersUsedByClosure(semanticModel, closure)))
            .Select(member => FindWidenedOrNull(member, compiledTypes))
            .FirstOrDefault(symbol => symbol != null);
        return widened == null
            ? null
            : WorkerReason.Of(HotReloadWorkerReasonCode.MethodTransformWidenedMemberUse, widened.ToDisplayString());
    }

    private static IEnumerable<ISymbol> MembersUsedByClosure(SemanticModel semanticModel, SyntaxNode closure)
    {
        return closure is QueryExpressionSyntax query && !StandsInAClosure(query)
            ? MembersUsedByTheLambdasOf(semanticModel, query)
            : closure.DescendantNodesAndSelf().SelectMany(node => MembersUsedAt(semanticModel, node));
    }

    private static bool StandsInAClosure(SyntaxNode node)
    {
        return node.Ancestors().Any(
            ancestor => ancestor is AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax);
    }

    // A query is a chain of calls that take its clauses as lambdas. The code around it makes those
    // calls and evaluates the sequences that they start from, and only the lambdas run elsewhere.
    private static IEnumerable<ISymbol> MembersUsedByTheLambdasOf(
        SemanticModel semanticModel,
        QueryExpressionSyntax query)
    {
        HashSet<SyntaxNode> ownSources = new HashSet<SyntaxNode>(SourcesReadBeforeTheLambdas(query));
        return query.DescendantNodes(node => !ownSources.Contains(node))
            .Where(node => !ownSources.Contains(node) && !IsCallOfTheChain(query, node))
            .SelectMany(node => MembersUsedAt(semanticModel, node));
    }

    // Why not a later from clause: a type given in it is converted to inside a lambda.
    private static bool IsCallOfTheChain(QueryExpressionSyntax query, SyntaxNode node)
    {
        bool isCall = node is QueryClauseSyntax or SelectOrGroupClauseSyntax or OrderingSyntax;
        return isCall
            && (node is not FromClauseSyntax || node == query.FromClause)
            && node.FirstAncestorOrSelf<QueryExpressionSyntax>() == query;
    }

    // The receiver of the first call, and the sequences given to joins.
    private static IEnumerable<SyntaxNode> SourcesReadBeforeTheLambdas(QueryExpressionSyntax query)
    {
        yield return query.FromClause.Expression;
        for (QueryBodySyntax body = query.Body; body != null; body = body.Continuation?.Body)
        {
            foreach (JoinClauseSyntax join in body.Clauses.OfType<JoinClauseSyntax>())
            {
                yield return join.InExpression;
            }
        }
    }

    private static IEnumerable<ISymbol> MembersUsedAt(SemanticModel semanticModel, SyntaxNode node)
    {
        return NameofRules.IsInsideNameofArgument(node)
            ? Enumerable.Empty<ISymbol>()
            : MembersNamedAt(semanticModel, node)
                .Where(member => member != null)
                .Concat(ImplicitCallTargets.FindCalledMethods(semanticModel, node));
    }

    // What of the symbol that the node names it calls: the running accessors have a visibility each,
    // a constant is written into the body by the compiler, and an event is reached through its backing
    // field unless it is subscribed to. Why no type: the Editor's Mono runtime checks the members that
    // code uses, with the type that declares them, but not a type that it only names, as in a cast,
    // a typeof or a type argument (measured).
    private static IEnumerable<ISymbol> MembersNamedAt(SemanticModel semanticModel, SyntaxNode node)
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
