using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>
/// Finds the method of a class that a 'foreach' walks with only in code that hot reload compiles. The
/// compiler takes the method of the class where it is public, whoever asks, and goes through the
/// interface otherwise. Hot reload compiles against a copy of the assembly with such methods made public.
/// </summary>
internal static class LoopMethodMadePublic
{
    /// <param name="patchModel">The binding that sees the members of the assembly that are not public.</param>
    internal static IMethodSymbol FindOrNull(SemanticModel patchModel, SyntaxNode node, IAssemblySymbol targetAssembly)
    {
        if (node is not CommonForEachStatementSyntax forEach)
        {
            return null;
        }

        bool isAsync = forEach.AwaitKeyword != default;
        IMethodSymbol taken = null;
        for (ITypeSymbol type = patchModel.GetTypeInfo(forEach.Expression).Type; type != null && taken == null; type = type.BaseType)
        {
            taken = type.GetMembers(isAsync ? "GetAsyncEnumerator" : "GetEnumerator")
                .OfType<IMethodSymbol>()
                .Where(method => IsAskedFor(method, isAsync) && IsInTheCopy(method, patchModel.Compilation, targetAssembly))
                // Why the one without parameters first: the compiler prefers it to one with default values.
                .OrderBy(method => method.Parameters.Length)
                .FirstOrDefault();
        }

        return taken is { IsStatic: false }
            && taken.DeclaredAccessibility != Accessibility.Public
            && IsMadePublic(taken.ContainingAssembly, patchModel.Compilation, targetAssembly)
                ? taken
                : null;
    }

    // Why default values count for 'await foreach' alone: the compiler looks at no parameters otherwise.
    private static bool IsAskedFor(IMethodSymbol method, bool isAsync)
    {
        return method.Arity == 0
            && (method.Parameters.IsEmpty || isAsync && method.Parameters.All(parameter => parameter.IsOptional));
    }

    // Why not one that the edit adds: the copy is made of what runs.
    private static bool IsInTheCopy(IMethodSymbol method, Compilation compilation, IAssemblySymbol targetAssembly)
    {
        return method.DeclaringSyntaxReferences.IsEmpty
            || IntroducedTypeAssemblies.FindRunningTypeOrNull(compilation, targetAssembly, method.ContainingType)
                is INamedTypeSymbol running
            && CompiledMemberMatcher.FindRunningMemberOrNull(running, method.OriginalDefinition) != null;
    }

    private static bool IsMadePublic(IAssemblySymbol assembly, Compilation compilation, IAssemblySymbol targetAssembly)
    {
        return SymbolEqualityComparer.Default.Equals(assembly, compilation.Assembly)
            || targetAssembly != null && assembly.Identity.Equals(targetAssembly.Identity)
            || IntroducedTypeAssemblies.Include(assembly);
    }
}
