using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>
/// Finds the extension method that a call on a receiver means when the call itself binds to nothing:
/// the edited source and its compiled copy both offer the methods of a public class, and only a call
/// that names the class means the one of the edited source.
/// </summary>
internal static class EditedExtensionCall
{
    /// <summary>
    /// The call in the form that names the class, or null when it means no method of the edited
    /// source. The standalone form is the one that <see cref="StandaloneExpression"/> gives.
    /// </summary>
    internal static InvocationExpressionSyntax FindStaticFormOrNull(
        SemanticModel semanticModel,
        InvocationExpressionSyntax call,
        ExpressionSyntax standalone)
    {
        if (standalone is not InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax } standaloneCall)
        {
            return null;
        }

        return semanticModel.GetSymbolInfo(call).CandidateSymbols
            .Where(candidate => SymbolEqualityComparer.Default.Equals(
                candidate.ContainingAssembly,
                semanticModel.Compilation.Assembly))
            .Select(candidate => candidate.ContainingType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat))
            .Distinct()
            .SelectMany(className => StaticForms(className, standaloneCall))
            .FirstOrDefault(form => semanticModel.GetSpeculativeSymbolInfo(
                call.SpanStart,
                form,
                SpeculativeBindingOption.BindAsExpression).Symbol is IMethodSymbol);
    }

    // Why with 'ref' as well: a 'this ref' parameter takes the receiver without the word, and the
    // static form needs it.
    private static IEnumerable<InvocationExpressionSyntax> StaticForms(
        string className,
        InvocationExpressionSyntax call)
    {
        MemberAccessExpressionSyntax access = (MemberAccessExpressionSyntax)call.Expression;
        ExpressionSyntax method = access.WithExpression(SyntaxFactory.ParseExpression(className));
        ArgumentSyntax receiver = SyntaxFactory.Argument(access.Expression);
        return new[] { receiver, receiver.WithRefKindKeyword(SyntaxFactory.Token(SyntaxKind.RefKeyword)) }
            .Select(first => SyntaxFactory.InvocationExpression(
                method,
                call.ArgumentList.WithArguments(call.ArgumentList.Arguments.Insert(0, first))));
    }
}
