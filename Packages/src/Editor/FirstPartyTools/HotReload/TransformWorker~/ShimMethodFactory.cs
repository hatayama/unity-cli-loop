using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Collections.Immutable;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

internal static class ShimMethodFactory
{
    public static MethodDeclarationSyntax ToShimMethod(
        MethodDeclarationSyntax rewrittenOriginal,
        IMethodSymbol methodSymbol)
    {
        TypeSyntax returnType = rewrittenOriginal.ReturnType.WithoutTrivia();
        SyntaxTokenList modifiers = SyntaxFactory.TokenList(
            SyntaxFactory.Token(SyntaxKind.PublicKeyword),
            SyntaxFactory.Token(SyntaxKind.StaticKeyword));

        // Async is preserved so the shim assembly still emits a state machine when the original
        // was async (transplant covers the stub; MoveNext stays in the shim assembly).
        if (rewrittenOriginal.Modifiers.Any(static modifier => modifier.IsKind(SyntaxKind.AsyncKeyword)))
        {
            modifiers = modifiers.Add(SyntaxFactory.Token(SyntaxKind.AsyncKeyword));
        }

        SeparatedSyntaxList<ParameterSyntax> parameters = BuildShimParameters(rewrittenOriginal, methodSymbol);
        MethodDeclarationSyntax shim = rewrittenOriginal
            .WithAttributeLists(default)
            .WithModifiers(modifiers)
            .WithReturnType(returnType)
            .WithParameterList(SyntaxFactory.ParameterList(parameters))
            .WithExplicitInterfaceSpecifier(null)
            .WithConstraintClauses(default)
            .WithLeadingTrivia(StripDirectiveTrivia(rewrittenOriginal.GetLeadingTrivia()))
            .WithTrailingTrivia(StripDirectiveTrivia(rewrittenOriginal.GetTrailingTrivia()));

        // Expression-bodied methods must keep their terminating semicolon; block bodies must not.
        return rewrittenOriginal.ExpressionBody != null
            ? shim.WithSemicolonToken(SyntaxFactory.Token(SyntaxKind.SemicolonToken))
            : shim.WithSemicolonToken(default);
    }

    /// <summary>
    /// Prepends the statements every shim of a member hot reload added starts with: for an
    /// instance member, a check that throws NullReferenceException on a null receiver before the
    /// body runs, the way a call to a compiled member does; then the increment of the shim's own
    /// invocation counter, which the Editor reports as the member's InvocationCount.
    /// </summary>
    /// <remarks>
    /// Why the receiver check is in the shim and not at the call site: compiled code evaluates
    /// the arguments before the null receiver throws, and a check at the call site would throw
    /// before them. Why the object cast: a UnityEngine.Object receiver would otherwise use
    /// Unity's == and also refuse a destroyed object, which a compiled call still reaches. An
    /// async or iterator shim throws when its body starts rather than at the call, which is still
    /// closer than running it. Why the increment follows the check: a call the check refuses
    /// never started the body. An iterator shim therefore counts when enumeration starts rather
    /// than at the call, because its whole body waits for the first MoveNext.
    /// </remarks>
    public static MethodDeclarationSyntax PrependAddedMemberPreamble(
        MethodDeclarationSyntax shim,
        IMethodSymbol methodSymbol,
        string invocationCounterFieldName)
    {
        bool checksReceiver = !methodSymbol.IsStatic && !methodSymbol.ContainingType.IsValueType;
        if (shim.Body != null)
        {
            // Why the body as a fallback: a block-bodied accessor shim is built without a
            // declaration annotation, and its '{' is the nearest line of the accessor.
            SyntaxNode blockLineSource = shim.HasAnnotations(TransformWorkerProgram.UloopLineAnnotationKind)
                ? (SyntaxNode)shim
                : shim.Body;
            return shim.WithBody(shim.Body.WithStatements(
                shim.Body.Statements.InsertRange(
                    0,
                    BuildPreamble(checksReceiver, invocationCounterFieldName, blockLineSource))));
        }

        if (shim.ExpressionBody == null)
        {
            throw new InvalidOperationException(
                "An added-member shim must have a block or expression body: " + shim.Identifier.ValueText);
        }

        ArrowExpressionClauseSyntax arrow = shim.ExpressionBody;
        StatementSyntax bodyStatement = ToBodyStatement(arrow.Expression, methodSymbol);
        // Why the annotations move to the statement: the #line mapping is injected from them. An
        // accessor arrow carries its own, which does not survive the change to a block; an
        // expression-bodied method carries the expression's line on the declaration instead,
        // where it would now map the '{' and preamble lines rather than the expression.
        SyntaxNode lineSource = arrow.HasAnnotations(TransformWorkerProgram.UloopLineAnnotationKind)
            ? (SyntaxNode)arrow
            : shim;
        bodyStatement = (StatementSyntax)PropertyGetterEmitter.TransferUloopLineAnnotations(lineSource, bodyStatement);
        List<StatementSyntax> statements = BuildPreamble(checksReceiver, invocationCounterFieldName, lineSource);
        statements.Add(bodyStatement);
        return shim
            .WithExpressionBody(null)
            .WithSemicolonToken(default)
            .WithBody(SyntaxFactory.Block(statements));
    }

    // Why the increment is mapped as well, though it never throws: unmapped, it would continue the
    // mapping of the '{' before it and take the line of the body's first statement.
    private static List<StatementSyntax> BuildPreamble(
        bool checksReceiver,
        string invocationCounterFieldName,
        SyntaxNode lineSource)
    {
        List<StatementSyntax> preamble = new List<StatementSyntax>(2);
        if (checksReceiver)
        {
            StatementSyntax guard = SyntaxFactory.ParseStatement(
                "if ((object)" + TransformWorkerProgramMarker.InstanceParameterName
                + " == null) throw new global::System.NullReferenceException();");
            preamble.Add(MapGuardToLine(guard, lineSource));
        }

        StatementSyntax increment = SyntaxFactory.ParseStatement(
            "global::System.Threading.Interlocked.Increment(ref " + invocationCounterFieldName + ");");
        preamble.Add((StatementSyntax)PropertyGetterEmitter.TransferUloopLineAnnotations(lineSource, increment));
        return preamble;
    }

    // Why mapped at all: an unannotated guard continues the mapping before it, which is the '{'
    // of a block body and the generated file's own line count for an arrow turned into a block,
    // so the stack of a null receiver would point at neither the declaration nor the arrow. Why
    // the throw as well as the if: formatting puts the throw on a line of its own, and the frame
    // reports the throw's.
    private static StatementSyntax MapGuardToLine(StatementSyntax guard, SyntaxNode lineSource)
    {
        IfStatementSyntax ifGuard = (IfStatementSyntax)guard;
        StatementSyntax mappedThrow = (StatementSyntax)PropertyGetterEmitter.TransferUloopLineAnnotations(
            lineSource,
            ifGuard.Statement);
        return (StatementSyntax)PropertyGetterEmitter.TransferUloopLineAnnotations(
            lineSource,
            ifGuard.WithStatement(mappedThrow));
    }

    // Why a throw expression is special: `=> throw ...` is legal only as an expression body, and
    // neither `return throw ...;` nor a throw expression statement compiles.
    private static StatementSyntax ToBodyStatement(ExpressionSyntax expression, IMethodSymbol methodSymbol)
    {
        if (expression is ThrowExpressionSyntax throwExpression)
        {
            return SyntaxFactory.ThrowStatement(throwExpression.Expression);
        }

        return ReturnsValue(methodSymbol)
            ? SyntaxFactory.ReturnStatement(expression)
            : SyntaxFactory.ExpressionStatement(expression);
    }

    // An async method returning a non-generic awaitable returns nothing from its body either.
    private static bool ReturnsValue(IMethodSymbol methodSymbol)
    {
        if (methodSymbol.ReturnsVoid)
        {
            return false;
        }

        if (!methodSymbol.IsAsync)
        {
            return true;
        }

        return methodSymbol.ReturnType is INamedTypeSymbol namedReturnType && namedReturnType.IsGenericType;
    }

    // Why strip directives: #if sits on the method's leading trivia while its matching #endif
    // belongs to the next token, so copied directives are unbalanced in the shim; #line mapping
    // is injected later from annotations and needs no user directives. Disabled text from an
    // inactive #if region would otherwise lose its guarding directives and become live code
    // inside the static shim class, causing CS0708 for instance fields.
    private static SyntaxTriviaList StripDirectiveTrivia(SyntaxTriviaList trivia)
    {
        List<SyntaxTrivia> kept = new List<SyntaxTrivia>();
        foreach (SyntaxTrivia item in trivia)
        {
            if (item.IsDirective || item.IsKind(SyntaxKind.DisabledTextTrivia))
            {
                continue;
            }

            kept.Add(item);
        }

        return SyntaxFactory.TriviaList(kept);
    }

    /// <summary>The type of a shim's instance parameter for a method declared on <paramref name="hostType"/>.</summary>
    internal static TypeSyntax BuildInstanceParameterType(INamedTypeSymbol hostType)
    {
        return SyntaxFactory.ParseTypeName(hostType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat));
    }

    private static SeparatedSyntaxList<ParameterSyntax> BuildShimParameters(
        MethodDeclarationSyntax rewrittenOriginal,
        IMethodSymbol methodSymbol)
    {
        List<ParameterSyntax> parameters = new List<ParameterSyntax>();
        if (!methodSymbol.IsStatic)
        {
            parameters.Add(
                SyntaxFactory.Parameter(SyntaxFactory.Identifier(TransformWorkerProgramMarker.InstanceParameterName))
                    .WithType(BuildInstanceParameterType(methodSymbol.ContainingType)));
        }

        foreach (ParameterSyntax originalParameter in rewrittenOriginal.ParameterList.Parameters)
        {
            parameters.Add(WithoutThis(originalParameter.WithoutTrivia()));
        }

        return SyntaxFactory.SeparatedList(parameters);
    }

    // Why no shim is an extension method: one that bears the name of its member would stand beside the
    // compiled member, and a call of either as an instance method would be ambiguous.
    private static ParameterSyntax WithoutThis(ParameterSyntax parameter)
    {
        return parameter.WithModifiers(SyntaxFactory.TokenList(
            parameter.Modifiers.Where(modifier => !modifier.IsKind(SyntaxKind.ThisKeyword))));
    }
}
