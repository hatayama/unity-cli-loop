using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>
/// Finds the method of a class that a 'foreach' walks with only in code that hot reload compiles. The
/// compiler takes the method of the class where it is public, whoever asks, and goes through the
/// interface otherwise. Hot reload compiles against a copy of what runs, with such methods made public.
/// </summary>
internal static class LoopMethodMadePublic
{
    /// <param name="model">The binding that tells what the loop walks through.</param>
    /// <param name="isPublicInTheCopy">Whether a method that runs with that accessibility is public in the copy.</param>
    internal static IMethodSymbol FindOrNull(
        SemanticModel model,
        SyntaxNode node,
        IAssemblySymbol targetAssembly,
        Func<Accessibility, bool> isPublicInTheCopy)
    {
        if (node is not CommonForEachStatementSyntax forEach)
        {
            return null;
        }

        bool isAsync = forEach.AwaitKeyword != default;
        for (ITypeSymbol type = model.GetTypeInfo(forEach.Expression).Type; type != null; type = type.BaseType)
        {
            if (IsPublic(MethodsAskedForIn(type, isAsync).FirstOrDefault()))
            {
                return null;
            }

            // Why not the methods of the source: the edit may have added one, changed it or taken it away.
            INamedTypeSymbol inTheCopy = type is INamedTypeSymbol named
                ? IntroducedTypeAssemblies.FindRunningTypeOrNull(model.Compilation, targetAssembly, named.OriginalDefinition)
                : null;
            IMethodSymbol taken = MethodsAskedForIn(inTheCopy, isAsync)
                .FirstOrDefault(method => isPublicInTheCopy(method.DeclaredAccessibility));
            if (taken != null)
            {
                return taken.IsStatic ? null : taken;
            }
        }

        return null;
    }

    private static bool IsPublic(IMethodSymbol methodOrNull)
    {
        return methodOrNull is { DeclaredAccessibility: Accessibility.Public };
    }

    // Why default values count for 'await foreach' alone: the compiler looks at no parameters otherwise.
    // Why the one without parameters first: the compiler prefers it to one with default values.
    private static IEnumerable<IMethodSymbol> MethodsAskedForIn(ITypeSymbol typeOrNull, bool isAsync)
    {
        return typeOrNull == null
            ? Enumerable.Empty<IMethodSymbol>()
            : typeOrNull.GetMembers(isAsync ? "GetAsyncEnumerator" : "GetEnumerator")
                .OfType<IMethodSymbol>()
                .Where(method => method.Arity == 0
                    && (method.Parameters.IsEmpty || isAsync && method.Parameters.All(parameter => parameter.IsOptional)))
                .OrderBy(method => method.Parameters.Length);
    }
}
