using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>
/// Where the compiler leaves out the call of a [Conditional] method, with its receiver and its
/// arguments. The answer depends on the file that the call stands in, while a patch holds code of
/// several files and calls some methods in another way, so the patch takes the answer from here.
/// </summary>
internal static class ConditionalCalls
{
    /// <summary>
    /// Whether the compiler leaves the call out, because the file defines none of the symbols that
    /// the called method names.
    /// </summary>
    internal static bool IsLeftOut(SemanticModel semanticModel, InvocationExpressionSyntax invocation)
    {
        if (AccessibilityRules.BoundSymbolOrNull(semanticModel, invocation) is not IMethodSymbol called)
        {
            return false;
        }

        List<string> symbols = SymbolsOf(NonPublicExtensionClassBind.EditedFormOf(semanticModel, invocation, called));
        return symbols.Count > 0 && !symbols.Any(symbol => FileSymbols.IsDefinedIn(invocation.SyntaxTree, symbol));
    }

    /// <summary>
    /// An expression without a value that does nothing, for the place of a call that is left out.
    /// </summary>
    // Why not an empty statement: a call can also be the body of a lambda or a part of a 'for'.
    internal static ExpressionSyntax CreateNoCall()
    {
        return SyntaxFactory.ParseExpression("default(global::System.Action)?.Invoke()");
    }

    // Why walk OverriddenMethod: an override of a [Conditional] method is conditional too, but the
    // attribute stays on the method it overrides.
    private static List<string> SymbolsOf(IMethodSymbol called)
    {
        List<string> symbols = new List<string>();
        for (IMethodSymbol method = called; method != null; method = method.OverriddenMethod)
        {
            symbols.AddRange(method.GetAttributes()
                .Where(attribute => attribute.AttributeClass?.ToDisplayString() == "System.Diagnostics.ConditionalAttribute")
                .Select(attribute => attribute.ConstructorArguments.FirstOrDefault().Value as string));
        }

        return symbols;
    }
}
