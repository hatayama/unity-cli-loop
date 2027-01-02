using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;

/// <summary>
/// Finds the uses of an internal member of a type whose file the run was not given, where the worker
/// sees a visible member in its place, such as one of a base type that the internal one hides. The
/// worker reports no error there, while the compile of the patch sees the internal member and uses it.
/// </summary>
internal static class UnpassedHidingMemberLookup
{
    internal const string Evidence = "it hides the visible member of that name";

    /// <summary>
    /// The nodes of the code with such a use, each with the member that the patch uses.
    /// </summary>
    internal static IEnumerable<(SyntaxNode Node, ISymbol Member)> FindAll(
        SemanticModel semanticModel,
        PatchBindingCompilation patchBinding,
        SyntaxNode code)
    {
        foreach (SyntaxNode node in code.DescendantNodesAndSelf())
        {
            if (!NameofRules.IsInsideNameofArgument(node) && FindOrNull(semanticModel, patchBinding, node) is ISymbol member)
            {
                yield return (node, member);
            }
        }
    }

    /// <summary>
    /// The internal member that the patch uses for this node in place of the visible one, or null.
    /// </summary>
    // Why not where the worker sees a member that is out of reach, such as a protected one: an accessor
    // stands for it.
    internal static ISymbol FindOrNull(SemanticModel semanticModel, PatchBindingCompilation patchBinding, SyntaxNode node)
    {
        if (MembersUsedAt(semanticModel, node).Any(AccessibilityRules.IsInaccessibleFromExternalAssembly))
        {
            return null;
        }

        return MembersUsedAt(patchBinding.ModelFor(node.SyntaxTree), node)
            .FirstOrDefault(member => patchBinding.IsOfTheTarget(member)
                && AccessibilityRules.IsInaccessibleFromExternalAssembly(member));
    }

    private static IEnumerable<ISymbol> MembersUsedAt(SemanticModel semanticModel, SyntaxNode node)
    {
        return OutOfReachUseGuard.MembersNamedAt(semanticModel, node)
            .Concat(ImplicitCallTargets.FindCalledMethods(semanticModel, node))
            .Where(member => member != null);
    }
}
