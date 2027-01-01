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
    /// The reason to skip a body whose <paramref name="roots"/> run in another assembly, or null when
    /// they use no such member.
    /// </summary>
    internal static WorkerReason FindSkipReasonOrNull(
        SemanticModel semanticModel,
        IEnumerable<SyntaxNode> roots,
        AddedEventLookup compiledTypes)
    {
        foreach (SyntaxNode node in roots.SelectMany(root => root.DescendantNodesAndSelf()))
        {
            if (NameofRules.IsInsideNameofArgument(node))
            {
                continue;
            }

            ISymbol widened = MembersUsedAt(semanticModel, node)
                .Select(member => FindWidenedOrNull(member, compiledTypes))
                .FirstOrDefault(symbol => symbol != null);
            if (widened != null)
            {
                return WorkerReason.Of(
                    HotReloadWorkerReasonCode.MethodTransformWidenedMemberUse,
                    widened.ToDisplayString());
            }
        }

        return null;
    }

    private static IEnumerable<ISymbol> MembersUsedAt(SemanticModel semanticModel, SyntaxNode node)
    {
        if (node is SimpleNameSyntax
            || node is ElementAccessExpressionSyntax
            || node is ElementBindingExpressionSyntax
            || node is BaseObjectCreationExpressionSyntax)
        {
            // Why this binding: it gives the compiled copy of an extension method whose class the edit
            // makes public, and an accessor already stands for that one.
            ISymbol symbol = AccessibilityRules.BoundSymbolOrNull(semanticModel, node);
            return CalledBy(symbol, AssignmentTargetRules.AccessedExpression(node)).Where(member => member != null);
        }

        return ImplicitCallTargets.FindCalledMethods(semanticModel, node);
    }

    // What of the symbol the access calls: the running accessors have a visibility each, a constant is
    // written into the body by the compiler, and an event is reached through its backing field
    // unless it is subscribed to.
    private static IEnumerable<ISymbol> CalledBy(ISymbol symbol, SyntaxNode access)
    {
        switch (symbol)
        {
            case INamedTypeSymbol:
            case IFieldSymbol { IsConst: false }:
                return new[] { symbol };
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

    // The member, or its type when that is what the edit made visible, as the edited source declares it.
    private static ISymbol FindWidenedOrNull(ISymbol used, AddedEventLookup compiledTypes)
    {
        ISymbol edited = used.OriginalDefinition;
        INamedTypeSymbol editedType = edited as INamedTypeSymbol ?? edited.ContainingType;
        if (editedType == null || AccessibilityRules.IsInaccessibleFromExternalAssembly(edited))
        {
            return null;
        }

        INamedTypeSymbol compiledType = compiledTypes.FindCompiledDeclaringTypeOrNull(editedType);
        if (compiledType == null)
        {
            return null;
        }

        if (AccessibilityRules.IsInaccessibleFromExternalAssembly(compiledType))
        {
            return editedType;
        }

        ISymbol compiled = compiledType.GetMembers(edited.Name).FirstOrDefault(member => IsCompiledFrom(member, edited));
        return compiled != null && AccessibilityRules.IsInaccessibleFromExternalAssembly(compiled)
            ? (edited as IMethodSymbol)?.AssociatedSymbol ?? edited
            : null;
    }

    private static bool IsCompiledFrom(ISymbol compiled, ISymbol edited)
    {
        return compiled is IMethodSymbol compiledMethod && edited is IMethodSymbol editedMethod
            ? AccessibilityRules.HaveTheSameSignature(compiledMethod, editedMethod)
            : compiled.Kind == edited.Kind;
    }
}
