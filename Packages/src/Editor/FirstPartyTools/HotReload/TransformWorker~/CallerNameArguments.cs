using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>
/// Writes out the names that the compiler fills in for [CallerMemberName] parameters. A shim runs
/// the edited body under a name of its own, so a name left out would be filled in with that one.
/// </summary>
internal static class CallerNameArguments
{
    private const string CallerMemberNameAttribute = "System.Runtime.CompilerServices.CallerMemberNameAttribute";

    /// <summary>
    /// The arguments to add to a call, a construction or an element access of the edited source, one
    /// for each such parameter that the use leaves out. Empty when it leaves out none.
    /// </summary>
    internal static ArgumentSyntax[] FindOmitted(
        SemanticModel semanticModel,
        ExpressionSyntax use,
        SeparatedSyntaxList<ArgumentSyntax> arguments)
    {
        IParameterSymbol[] omitted = ParametersFilledIn(semanticModel, use, arguments)
            .Where(parameter => TakesCallerName(parameter) && !arguments.Any(argument => IsNamed(argument, parameter)))
            .ToArray();
        if (omitted.Length == 0)
        {
            return System.Array.Empty<ArgumentSyntax>();
        }

        ExpressionSyntax callerName = SyntaxFactory.LiteralExpression(
            SyntaxKind.StringLiteralExpression,
            SyntaxFactory.Literal(CallerName(semanticModel, use)));
        return omitted
            .Select(parameter => SyntaxFactory.Argument(
                SyntaxFactory.NameColon(SyntaxFactory.IdentifierName(parameter.Name)),
                default,
                callerName))
            .ToArray();
    }

    // The parameters behind those that the use fills by position.
    private static IEnumerable<IParameterSymbol> ParametersFilledIn(
        SemanticModel semanticModel,
        ExpressionSyntax use,
        SeparatedSyntaxList<ArgumentSyntax> arguments)
    {
        int positional = arguments.Count(argument => argument.NameColon == null);
        ISymbol used = AccessibilityRules.ResolvedSymbolOrNull(semanticModel, use);
        if (used is IPropertySymbol indexer)
        {
            return indexer.Parameters.Skip(positional);
        }

        if (used is IMethodSymbol method)
        {
            return method.Parameters.Skip(positional);
        }

        // The static form takes the receiver as its first argument.
        IMethodSymbol staticForm = FindEditedExtensionOrNull(semanticModel, use);
        return staticForm == null
            ? Enumerable.Empty<IParameterSymbol>()
            : staticForm.Parameters.Skip(positional + 1);
    }

    // Why the static form is bound: an extension method of a public class is offered twice, by the
    // edited source and by its compiled copy, and a call on a receiver cannot choose between the two.
    // A call that names the class means the one of the edited source.
    private static IMethodSymbol FindEditedExtensionOrNull(SemanticModel semanticModel, ExpressionSyntax use)
    {
        if (use is not InvocationExpressionSyntax invocation
            || invocation.Expression is not MemberAccessExpressionSyntax memberAccess)
        {
            return null;
        }

        ArgumentListSyntax withReceiver = invocation.ArgumentList.WithArguments(
            invocation.ArgumentList.Arguments.Insert(0, SyntaxFactory.Argument(memberAccess.Expression)));
        return semanticModel.GetSymbolInfo(use).CandidateSymbols
            .Where(candidate => SymbolEqualityComparer.Default.Equals(
                candidate.ContainingAssembly,
                semanticModel.Compilation.Assembly))
            .Select(candidate => candidate.ContainingType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat))
            .Distinct()
            .Select(className => SyntaxFactory.InvocationExpression(
                SyntaxFactory.MemberAccessExpression(
                    SyntaxKind.SimpleMemberAccessExpression,
                    SyntaxFactory.ParseExpression(className),
                    memberAccess.Name),
                withReceiver))
            .Select(call => semanticModel.GetSpeculativeSymbolInfo(
                use.SpanStart,
                call,
                SpeculativeBindingOption.BindAsExpression).Symbol)
            .OfType<IMethodSymbol>()
            .FirstOrDefault();
    }

    private static bool TakesCallerName(IParameterSymbol parameter)
    {
        return parameter.GetAttributes().Any(
            attribute => attribute.AttributeClass?.ToDisplayString() == CallerMemberNameAttribute);
    }

    private static bool IsNamed(ArgumentSyntax argument, IParameterSymbol parameter)
    {
        return argument.NameColon?.Name.Identifier.ValueText == parameter.Name;
    }

    // The name that the compiler gives: code in a lambda or a local function counts for the member
    // around it, an accessor for its property, an indexer under its name in metadata, and an
    // explicit interface implementation without the interface.
    private static string CallerName(SemanticModel semanticModel, ExpressionSyntax use)
    {
        ISymbol member = semanticModel.GetEnclosingSymbol(use.SpanStart);
        while (member is IMethodSymbol { MethodKind: MethodKind.AnonymousFunction or MethodKind.LocalFunction })
        {
            member = member.ContainingSymbol;
        }

        ISymbol named = (member as IMethodSymbol)?.AssociatedSymbol ?? member;
        string name = named is IPropertySymbol { IsIndexer: true } ? named.MetadataName : named.Name;
        return name.Substring(name.LastIndexOf('.') + 1);
    }
}
