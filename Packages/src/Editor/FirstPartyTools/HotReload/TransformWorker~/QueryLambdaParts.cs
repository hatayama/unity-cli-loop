using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>
/// Which parts of a query run in lambdas. A query is a chain of calls that take its clauses as
/// lambdas. The code around the query makes those calls, and evaluates the sequences that they start
/// from.
/// </summary>
internal static class QueryLambdaParts
{
    internal static IEnumerable<SyntaxNode> Find(QueryExpressionSyntax query)
    {
        for (QueryBodySyntax body = query.Body; body != null; body = body.Continuation?.Body)
        {
            foreach (SyntaxNode part in body.Clauses.SelectMany(PartsOf).Concat(PartsOf(body.SelectOrGroup)))
            {
                yield return part;
            }
        }
    }

    // Why the type of a later from clause: each element of its sequence is converted in the lambda that
    // gives the sequence. A join converts the elements of a sequence that the code around it evaluates.
    private static IEnumerable<SyntaxNode> PartsOf(SyntaxNode clause)
    {
        IEnumerable<SyntaxNode> parts = clause switch
        {
            FromClauseSyntax from => new SyntaxNode[] { from.Type, from.Expression },
            LetClauseSyntax let => new[] { let.Expression },
            WhereClauseSyntax where => new[] { where.Condition },
            JoinClauseSyntax join => new[] { join.LeftExpression, join.RightExpression },
            OrderByClauseSyntax orderBy => orderBy.Orderings.Select(ordering => ordering.Expression),
            SelectClauseSyntax select => new[] { select.Expression },
            GroupClauseSyntax group => new[] { group.GroupExpression, group.ByExpression },
            _ => throw new InvalidOperationException("Unknown query clause: " + clause.Kind())
        };
        return parts.Where(part => part != null);
    }
}
