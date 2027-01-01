using System.Collections.Generic;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>
/// Where the shim of a member goes, and under which name.
/// </summary>
internal sealed class ShimPlacement
{
    private ShimPlacement(ShimTypeBuilder shimType, string methodName)
    {
        ShimType = shimType;
        MethodName = methodName;
    }

    internal ShimTypeBuilder ShimType { get; }

    internal string MethodName { get; }

    /// <summary>
    /// The place for the shim of a method or accessor of the type that runs <paramref name="code"/>,
    /// or no code of the source when that is null. The shims of a type share a shim type, and a
    /// number tells their names apart. Code that has the compiler fill in the name of the member
    /// around it is the exception: its shim bears the name that the compiler gives in the member.
    /// </summary>
    internal static ShimPlacement Choose(
        TypeEmitState typeState,
        IMethodSymbol member,
        SyntaxNode code,
        List<UsingDirectiveSyntax> assemblyGlobalUsings,
        List<ShimTypeBuilder> shimTypes,
        ShimNameAllocator shimNames)
    {
        // Why a type of its own: overloads and the accessors of one property give the same name, and
        // the Editor finds a shim by its name alone.
        if (code != null
            && CallerNames.MayBeAskedForIn(
                typeState.SourceUnit.SemanticModel,
                typeState.SourceUnit.PatchBinding,
                typeState.TargetAssembly,
                code))
        {
            return new ShimPlacement(
                AddShimType(typeState, assemblyGlobalUsings, shimTypes, shimNames),
                CallerNames.NameGivenBy(member));
        }

        typeState.CurrentShimType ??= AddShimType(typeState, assemblyGlobalUsings, shimTypes, shimNames);
        return new ShimPlacement(
            typeState.CurrentShimType,
            shimNames.NextShimMethodName(NumberedNameBase(typeState.SourceUnit.ExplicitImplementations, member)));
    }

    /// <summary>The expression that names the shim method from any other shim.</summary>
    internal ExpressionSyntax CreateReference()
    {
        // Why the resolved namespace: a type from the global namespace gets a synthesized one,
        // so naming the shim without it would not compile.
        return SyntaxFactory.MemberAccessExpression(
            SyntaxKind.SimpleMemberAccessExpression,
            SyntaxFactory.ParseTypeName(
                "global::" + ShimNamespaceNames.ResolveShimNamespaceName(ShimType.NamespaceName) + "." + ShimType.ShimTypeName),
            SyntaxFactory.IdentifierName(ShimTypeBuilder.ToIdentifier(MethodName)));
    }

    // Why the interface member's name: an explicit implementation's own name is dotted
    // (Ns.IFoo.Run), which is not a legal identifier.
    private static string NumberedNameBase(ExplicitImplementationMatcher explicitImplementations, IMethodSymbol member)
    {
        return explicitImplementations.IsExplicitImplementation(member)
            ? explicitImplementations.ImplementedMemberName(member)
            : member.Name;
    }

    private static ShimTypeBuilder AddShimType(
        TypeEmitState typeState,
        List<UsingDirectiveSyntax> assemblyGlobalUsings,
        List<ShimTypeBuilder> shimTypes,
        ShimNameAllocator shimNames)
    {
        INamespaceSymbol containingNamespace = typeState.TypeSymbol.ContainingNamespace;
        ShimTypeBuilder shimType = new ShimTypeBuilder(
            shimNames.NextShimTypeName(typeState.TypeSymbol.Name),
            containingNamespace == null || containingNamespace.IsGlobalNamespace
                ? string.Empty
                : containingNamespace.ToDisplayString(),
            WorkerUsingCollector.CollectUsingsForType(
                typeState.SourceUnit.BindingRoot,
                typeState.TypeDeclaration,
                assemblyGlobalUsings),
            typeState.SourceUnit.Input.ProjectRelativePath);
        shimTypes.Add(shimType);
        return shimType;
    }
}
