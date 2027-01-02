using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using io.github.hatayama.UnityCliLoop.FirstPartyTools;

/// <summary>
/// Finds a use of a member that the edit adds on a value that code outside the reload hands out. For
/// the worker such a value has the type of the last compile, which lacks the added member. Where it has
/// another member that the use fits, such as one that the added member hides, that one would run
/// instead, without a word.
/// </summary>
internal static class CompiledCopyUseGuard
{
    internal static WorkerReason FindSkipReasonOrNull(
        IEnumerable<SyntaxNode> nodesThatRun,
        SemanticModel semanticModel,
        IAssemblySymbol targetAssembly)
    {
        ISymbol added = nodesThatRun
            .Where(node => !NameofRules.IsInsideNameofArgument(node))
            .Select(node => FindNamedAtOrNull(node, semanticModel, targetAssembly)
                ?? FindCalledByTheCompilerAtOrNull(node, semanticModel, targetAssembly))
            .FirstOrDefault(member => member != null);
        return added == null
            ? null
            : WorkerReason.Of(HotReloadWorkerReasonCode.AddedMemberOnAValueOfTheLastCompile, added.ToDisplayString());
    }

    // Why not a use that the worker binds to nothing: it is redirected by its name, or the compile of
    // the patch reports it.
    private static ISymbol FindNamedAtOrNull(SyntaxNode node, SemanticModel semanticModel, IAssemblySymbol targetAssembly)
    {
        if (node is not (InvocationExpressionSyntax or SimpleNameSyntax)
            || (node is SimpleNameSyntax name && AddedCallSiteGuard.IsInvocationCalleeName(name))
            || HiddenMemberPickGuard.ReceiverExpressionOrNull(node) is not ExpressionSyntax receiver
            || semanticModel.GetSymbolInfo(node).Symbol is not ISymbol bound
            || EditedFormsOf(semanticModel.GetTypeInfo(receiver).Type, bound, semanticModel, targetAssembly).FirstOrDefault()
                is not INamedTypeSymbol edited)
        {
            return null;
        }

        // The same use on a value of the edited type. Why the candidates as well: a method without a
        // call, as for a delegate, has no single meaning there.
        ExpressionSyntax access = SyntaxFactory.MemberAccessExpression(
            SyntaxKind.SimpleMemberAccessExpression,
            SyntaxFactory.ParseExpression("default(" + edited.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) + ")"),
            NameOf(node).WithoutTrivia());
        SymbolInfo meant = semanticModel.GetSpeculativeSymbolInfo(
            node.SpanStart,
            node is InvocationExpressionSyntax invocation ? invocation.WithExpression(access) : access,
            SpeculativeBindingOption.BindAsExpression);
        return meant.CandidateSymbols.Prepend(meant.Symbol)
            .FirstOrDefault(member => member != null && IsAdded(member, targetAssembly));
    }

    // Why by the name alone: what the compiler calls has no form in the source that could be bound again.
    private static ISymbol FindCalledByTheCompilerAtOrNull(SyntaxNode node, SemanticModel semanticModel, IAssemblySymbol targetAssembly)
    {
        return ImplicitCallTargets.FindCalledMethods(semanticModel, node)
            .Select(method => method.AssociatedSymbol ?? method)
            .SelectMany(called => ValuesWorkedOnAt(node)
                .SelectMany(value => EditedFormsOf(semanticModel.GetTypeInfo(value).Type, called, semanticModel, targetAssembly))
                .SelectMany(edited => edited.GetMembers(called.Name)))
            .FirstOrDefault(member => IsAdded(member, targetAssembly));
    }

    private static IEnumerable<ExpressionSyntax> ValuesWorkedOnAt(SyntaxNode node)
    {
        SyntaxNode code = node switch
        {
            CommonForEachStatementSyntax forEach => forEach.Expression,
            InitializerExpressionSyntax initializer => initializer.Parent,
            _ => node
        };
        return code.DescendantNodesAndSelf().OfType<ExpressionSyntax>();
    }

    private static SimpleNameSyntax NameOf(SyntaxNode node)
    {
        return (node as InvocationExpressionSyntax)?.Expression switch
        {
            MemberAccessExpressionSyntax access => access.Name,
            MemberBindingExpressionSyntax binding => binding.Name,
            _ => (SimpleNameSyntax)node
        };
    }

    // The run's declarations of a type of the last compile and of such types among its bases. Why none
    // beyond the type that declares the used member: what the edit adds further down does not hide it.
    private static IEnumerable<INamedTypeSymbol> EditedFormsOf(
        ITypeSymbol type,
        ISymbol used,
        SemanticModel semanticModel,
        IAssemblySymbol targetAssembly)
    {
        for (ITypeSymbol current = type; current != null; current = current.BaseType)
        {
            if (CompiledCopyTypeMapper.MapOrNull(current, semanticModel.Compilation, targetAssembly)
                is INamedTypeSymbol { DeclaringSyntaxReferences: { IsEmpty: false } } edited)
            {
                yield return edited;
            }

            if (SymbolEqualityComparer.Default.Equals(current.OriginalDefinition, used.ContainingType.OriginalDefinition))
            {
                yield break;
            }
        }
    }

    private static bool IsAdded(ISymbol member, IAssemblySymbol targetAssembly)
    {
        ISymbol declared = member is IPropertySymbol property ? property.GetMethod ?? property.SetMethod : member;
        return member is not ITypeSymbol
            && !member.DeclaringSyntaxReferences.IsEmpty
            && targetAssembly.GetTypeByMetadataName(ConstDriftCollector.ToReflectionMetadataName(member.ContainingType))
                is INamedTypeSymbol compiledType
            && CompiledMemberMatcher.FindRunningMemberOrNull(compiledType, declared.OriginalDefinition) == null;
    }
}
