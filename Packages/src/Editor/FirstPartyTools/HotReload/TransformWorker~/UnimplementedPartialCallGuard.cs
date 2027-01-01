using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using io.github.hatayama.UnityCliLoop.FirstPartyTools;

/// <summary>
/// Finds calls of partial methods that no part of the type implements. The compiler leaves such a
/// call out, arguments included, and the running assembly holds no method to call in its place.
/// </summary>
internal static class UnimplementedPartialCallGuard
{
    /// <summary>
    /// The reason to skip a body that holds such a call, or null when it holds none.
    /// </summary>
    internal static WorkerReason FindSkipReasonOrNull(
        SemanticModel semanticModel,
        SyntaxNode bodyNode,
        AddedEventLookup compiledTypes)
    {
        IMethodSymbol unimplemented = bodyNode.DescendantNodesAndSelf()
            .OfType<InvocationExpressionSyntax>()
            .Select(call => semanticModel.GetSymbolInfo(call).Symbol?.OriginalDefinition)
            .OfType<IMethodSymbol>()
            .FirstOrDefault(method => IsUnimplemented(method, compiledTypes));
        return unimplemented == null
            ? null
            : WorkerReason.Of(
                HotReloadWorkerReasonCode.MethodTransformUnimplementedPartialCall,
                unimplemented.ToDisplayString());
    }

    // Why the compiled type is asked too: a source generator may implement the method, in a part
    // that no file on disk holds.
    private static bool IsUnimplemented(IMethodSymbol method, AddedEventLookup compiledTypes)
    {
        if (!method.IsPartialDefinition || method.PartialImplementationPart != null)
        {
            return false;
        }

        INamedTypeSymbol compiledType = compiledTypes.FindCompiledDeclaringTypeOrNull(method.ContainingType);
        return compiledType == null || CompiledMemberMatcher.FindCompiledOrdinaryMethod(compiledType, method) == null;
    }
}
