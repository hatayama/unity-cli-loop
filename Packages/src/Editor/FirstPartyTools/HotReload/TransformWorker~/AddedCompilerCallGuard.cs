using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using io.github.hatayama.UnityCliLoop.FirstPartyTools;

/// <summary>
/// Finds a call of a method or an accessor that the edit adds, where only the compiler writes the
/// call, as for foreach or a deconstruction. A written call is redirected to the patch that holds the
/// added member. The compiler picks the one of other syntax by its own rules, and in the patch those
/// see the compiled type alone: a member with the same name that the added one hides would run
/// instead, without a word.
/// </summary>
internal static class AddedCompilerCallGuard
{
    internal static WorkerReason FindSkipReasonOrNull(
        IEnumerable<SyntaxNode> nodesThatRun,
        SemanticModel semanticModel,
        AddedMethodCatalog addedMethods,
        AddedPropertyCatalog addedProperties)
    {
        IMethodSymbol added = nodesThatRun
            .SelectMany(node => ImplicitCallTargets.FindCalledMethods(semanticModel, node))
            .Select(method => method.OriginalDefinition)
            .FirstOrDefault(method => IsAdded(method, addedMethods, addedProperties));
        return added == null
            ? null
            : WorkerReason.Of(
                HotReloadWorkerReasonCode.AddedMemberCalledByTheCompiler,
                (added.AssociatedSymbol ?? added).ToDisplayString());
    }

    private static bool IsAdded(IMethodSymbol method, AddedMethodCatalog addedMethods, AddedPropertyCatalog addedProperties)
    {
        return method.AssociatedSymbol is IPropertySymbol property
            ? addedProperties?.FindBySymbolOrNull(property) != null
            : addedMethods.IsClassifiedAdded(WorkerMethodKeys.BuildMethodKeyFromSymbol(method));
    }
}
