using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using io.github.hatayama.UnityCliLoop.FirstPartyTools;

// The type-level steps the ordinary method queue takes before it can queue a single method:
// refusing every method of a type the compiled assembly does not have yet, and warning about an
// added Unity message.
internal static class OrdinaryMethodShimTypes
{
    internal static void SkipAllMethodsOnUncompiledType(
        TypeEmitState typeState,
        SemanticModel semanticModel,
        List<WorkerSkipped> skipped,
        AddedMethodCatalog addedMethodCatalog)
    {
        typeState.TypeIsAbsentFromCompiledAssembly = true;
        addedMethodCatalog.AddAddedTypeSyntaxKey(typeState.TypeMetadataNameFromSyntax);
        foreach (MethodDeclarationSyntax methodDeclaration in typeState.TypeDeclaration.Members
            .OfType<MethodDeclarationSyntax>())
        {
            IMethodSymbol methodSymbol = semanticModel.GetDeclaredSymbol(methodDeclaration);
            if (methodSymbol == null)
            {
                continue;
            }

            skipped.Add(new WorkerSkipped
            {
                SourceProjectRelativePath = typeState.SourceUnit.Input.ProjectRelativePath,
                Method = WorkerMethodKeys.FormatMethodLabel(methodSymbol),
                Reason = WorkerReason.Of(HotReloadWorkerReasonCode.AddedMethodTypeNotIntroduced)
            });
        }
    }
}
