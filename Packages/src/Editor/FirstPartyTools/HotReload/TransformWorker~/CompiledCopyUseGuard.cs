using System.Collections.Generic;
using Microsoft.CodeAnalysis;
using io.github.hatayama.UnityCliLoop.FirstPartyTools;

/// <summary>
/// Refuses code that may use a member which the edit adds on a value that code outside the reload hands
/// out. Where the type of the last compile has another member that the use fits, such as one that the
/// added member hides, that one would run instead, without a word.
/// </summary>
internal static class CompiledCopyUseGuard
{
    internal static WorkerReason FindSkipReasonOrNull(
        IEnumerable<SyntaxNode> nodesThatRun,
        SemanticModel semanticModel,
        IAssemblySymbol targetAssembly)
    {
        ISymbol added = new CompiledCopyUses(semanticModel, targetAssembly, nodesThatRun).FindAddedInPlaceOfAnotherOrNull();
        return added == null
            ? null
            : WorkerReason.Of(
                HotReloadWorkerReasonCode.AddedMemberOnAValueOfTheLastCompile,
                (added is IMethodSymbol method ? AccessibilityRules.UnreducedMethod(method) : added).ToDisplayString());
    }
}
