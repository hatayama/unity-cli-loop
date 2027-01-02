using System;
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
internal sealed class ConditionalCalls
{
    private readonly SemanticModel _semanticModel;
    private readonly PatchBindingCompilation _patchBinding;

    internal ConditionalCalls(SemanticModel semanticModel, PatchBindingCompilation patchBinding)
    {
        _semanticModel = semanticModel ?? throw new ArgumentNullException(nameof(semanticModel));
        _patchBinding = patchBinding ?? throw new ArgumentNullException(nameof(patchBinding));
    }

    /// <summary>
    /// The expression without a value that stands for the node in a patch, where the node is a call
    /// that the compiler leaves out because the file defines none of the symbols that the called
    /// method names. Null for every other node. With a conditional access in front, the call is the
    /// whole expression.
    /// </summary>
    internal ExpressionSyntax FindReplacementOrNull(SyntaxNode node)
    {
        return IsLeftOut(node) ? CreateNoCall(node).WithTriviaFrom(node) : null;
    }

    /// <summary>
    /// The code and every node in it, except for each call that the compiler leaves out and what stands in
    /// it.
    /// </summary>
    internal IEnumerable<SyntaxNode> FindNodesThatRun(SyntaxNode code)
    {
        HashSet<SyntaxNode> leftOut = new HashSet<SyntaxNode>();
        SyntaxNode[] nodes = code.DescendantNodesAndSelf(node => !IsLeftOut(node) || !leftOut.Add(node)).ToArray();
        return nodes.Where(node => !leftOut.Contains(node));
    }

    private bool IsLeftOut(SyntaxNode node)
    {
        SyntaxNode last = node;
        while (last is ConditionalAccessExpressionSyntax access)
        {
            last = access.WhenNotNull;
        }

        if (last is not InvocationExpressionSyntax invocation)
        {
            return false;
        }

        IReadOnlyList<IMethodSymbol> callable = _patchBinding.FindCallableMethods(_semanticModel, invocation);
        return callable.Count > 0
            && callable.All(called => LeavesOut(invocation, called))
            && !IsChosenThroughAHiddenMember(node, invocation);
    }

    // Whether the binding of the patch takes the call for that of such a method only because it uses a
    // member that the code cannot reach, such as a better match for an argument. The compiler may call
    // another method then, and the call has to stay for the check that refuses the member.
    private bool IsChosenThroughAHiddenMember(SyntaxNode call, InvocationExpressionSyntax invocation)
    {
        // Why the enforcing binding: the worker's own one takes a private method of an edited class as well.
        SemanticModel enforcingModel = AccessibilityRules.EnforcingModel(_semanticModel);
        bool isLeftOutAnyway = enforcingModel.GetSymbolInfo(invocation).Symbol is IMethodSymbol seen
            && LeavesOut(invocation, seen);
        return !isLeftOutAnyway
            && HiddenMemberPickGuard.FindOrNull(
                _semanticModel,
                call.DescendantNodesAndSelf(),
                _patchBinding.TargetAssemblyOrNull,
                _patchBinding) != null;
    }

    private bool LeavesOut(InvocationExpressionSyntax invocation, IMethodSymbol called)
    {
        // Why not where a symbol is unknown, as one that a file outside the reload now names: the file may
        // define it.
        List<string> symbols = SymbolsOf(NonPublicExtensionClassBind.EditedFormOf(_semanticModel, invocation, called));
        return symbols.Count > 0
            && symbols.All(symbol => symbol != null && !FileSymbols.IsDefinedIn(invocation.SyntaxTree, symbol));
    }

    // Why not an empty statement: a call can also be the body of a lambda or a part of a 'for'.
    // Why the variables: the code after the call can use one that the call declares. The compiler takes
    // it for declared and not assigned, and so it does here.
    private ExpressionSyntax CreateNoCall(SyntaxNode call)
    {
        string[] variables = FindVariablesUsedOutside(call)
            .Select(variable => DefaultOf(variable.Type) + " is var @" + variable.Name)
            .ToArray();
        return SyntaxFactory.ParseExpression(variables.Length == 0
            ? "default(global::System.Action)?.Invoke()"
            : "default(global::System.Action<bool>)?.Invoke(" + string.Join(" & ", variables) + ")");
    }

    // Why not 'default' for an anonymous type: the type has no name, and an object with the same
    // properties has the same type. Nothing of it runs.
    private static string DefaultOf(ITypeSymbol type)
    {
        if (type.IsAnonymousType)
        {
            return "new { " + string.Join(", ", type.GetMembers()
                .OfType<IPropertySymbol>()
                .Select(property => "@" + property.Name + " = " + DefaultOf(property.Type))) + " }";
        }

        return type is IArrayTypeSymbol array && HoldsAnonymousType(array)
            ? "new[" + new string(',', array.Rank - 1) + "] "
                + string.Concat(Enumerable.Repeat("{ ", array.Rank))
                + DefaultOf(array.ElementType)
                + string.Concat(Enumerable.Repeat(" }", array.Rank))
            : "default(" + type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) + ")";
    }

    private static bool HoldsAnonymousType(ITypeSymbol type)
    {
        return type.IsAnonymousType || type is IArrayTypeSymbol array && HoldsAnonymousType(array.ElementType);
    }

    private IEnumerable<ILocalSymbol> FindVariablesUsedOutside(SyntaxNode call)
    {
        SemanticModel patchModel = _patchBinding.ModelFor(call.SyntaxTree);
        SyntaxNode member = call.Ancestors().OfType<MemberDeclarationSyntax>().First();
        return call.DescendantNodes()
            .OfType<SingleVariableDesignationSyntax>()
            .Select(declaration => patchModel.GetDeclaredSymbol(declaration) as ILocalSymbol)
            .Where(variable => variable != null && member.DescendantNodes()
                .OfType<IdentifierNameSyntax>()
                .Any(name => name.Identifier.ValueText == variable.Name
                    && !call.Span.Contains(name.Span)
                    && SymbolEqualityComparer.Default.Equals(patchModel.GetSymbolInfo(name).Symbol, variable)));
    }

    // Why walk OverriddenMethod: an override of a [Conditional] method is conditional too, but the
    // attribute stays on the method it overrides.
    private List<string> SymbolsOf(IMethodSymbol called)
    {
        List<string> symbols = new List<string>();
        for (IMethodSymbol method = called; method != null; method = method.OverriddenMethod)
        {
            symbols.AddRange(method.GetAttributes()
                .Where(attribute => attribute.AttributeClass?.ToDisplayString() == "System.Diagnostics.ConditionalAttribute")
                .Select(SymbolNamedBy));
        }

        return symbols;
    }

    // Why from the source where there is any: the attributes of an edited method are bound without the
    // constants that only the compiled assembly may read.
    private string SymbolNamedBy(AttributeData attribute)
    {
        return attribute.ApplicationSyntaxReference?.GetSyntax() is AttributeSyntax { ArgumentList: { Arguments: { Count: > 0 } arguments } } source
            ? _patchBinding.ModelFor(source.SyntaxTree).GetConstantValue(arguments[0].Expression).Value as string
            : attribute.ConstructorArguments.FirstOrDefault().Value as string;
    }
}
