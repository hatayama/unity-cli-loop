using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>
/// Finds the uses of an internal member of a type whose file the run was not given, where the worker
/// sees a visible member in its place, such as one of a base type that the internal one hides. The
/// worker reports no error there, while the compile of the patch sees the internal member and uses it.
/// </summary>
internal static class UnpassedHidingMemberLookup
{
    internal const string Evidence = "it hides the visible member of that name";

    /// <summary>
    /// The nodes of the code with such a use, each with the member that the patch uses. None in a call that
    /// the compiler leaves out.
    /// </summary>
    internal static IEnumerable<(SyntaxNode Node, ISymbol Member)> FindAll(
        SemanticModel semanticModel,
        PatchBindingCompilation patchBinding,
        SyntaxNode code)
    {
        foreach (SyntaxNode node in new ConditionalCalls(semanticModel, patchBinding).FindNodesThatRun(code))
        {
            if (!NameofRules.IsInsideNameofArgument(node) && FindOrNull(semanticModel, patchBinding, node) is ISymbol member)
            {
                yield return (node, member);
            }
        }
    }

    /// <summary>
    /// The internal member that the patch uses for this node in place of the one that the worker sees, or
    /// null.
    /// </summary>
    // Why not one that the worker sees as well, such as a protected one: an accessor stands for it.
    internal static ISymbol FindOrNull(SemanticModel semanticModel, PatchBindingCompilation patchBinding, SyntaxNode node)
    {
        string[] seen = MembersUsedAt(semanticModel, node).Select(IdentityOf).ToArray();
        return MembersUsedAt(patchBinding.ModelFor(node.SyntaxTree), node)
            .FirstOrDefault(member => patchBinding.IsOfTheTarget(member)
                && AccessibilityRules.IsInaccessibleFromExternalAssembly(member)
                && !seen.Contains(IdentityOf(member))
                && !IsExtensionNamedOnAType(semanticModel, node, member));
    }

    // Whether the code names the extension method on a type, as in 'int.Name(1)'. That calls nothing, and
    // a newer compiler finds the method all the same and reports the call. Its own class calls it.
    private static bool IsExtensionNamedOnAType(SemanticModel semanticModel, SyntaxNode node, ISymbol member)
    {
        return member is IMethodSymbol { IsExtensionMethod: true }
            && HiddenMemberPickGuard.ReceiverExpressionOrNull(node) is ExpressionSyntax receiver
            && semanticModel.GetSymbolInfo(receiver).Symbol is ITypeSymbol type
            && IdentityOf(type) != IdentityOf(member.ContainingType);
    }

    // Why not the symbols: each binding has its own for the same member.
    private static string IdentityOf(ISymbol member)
    {
        return member.OriginalDefinition.GetDocumentationCommentId();
    }

    private static IEnumerable<ISymbol> MembersUsedAt(SemanticModel semanticModel, SyntaxNode node)
    {
        return OutOfReachUseGuard.MembersNamedAt(semanticModel, node)
            .Concat(ImplicitCallTargets.FindCalledMethods(semanticModel, node))
            .Where(member => member != null);
    }
}
