using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Finds the members that the edit adds and that code may mean, while the worker sees another member
/// there or none. That happens with a value that code outside the reload hands out: for the worker it
/// has the type of the last compile, which lacks what the edit adds, and it is no value of the edited
/// type where it is passed on.
/// </summary>
internal sealed class CompiledCopyUses
{
    private readonly SemanticModel _semanticModel;
    private readonly IAssemblySymbol _targetAssembly;
    private readonly SyntaxNode[] _nodes;
    private readonly int _position;
    private readonly Lazy<ITypeSymbol[]> _typesOfTheLastCompile;

    /// <param name="nodes">The code, without the parts that the compiler leaves out.</param>
    /// <param name="targetAssemblyOrNull">Null when the run could not read it, and nothing is found then.</param>
    internal CompiledCopyUses(SemanticModel semanticModel, IAssemblySymbol targetAssemblyOrNull, IEnumerable<SyntaxNode> nodes)
    {
        _semanticModel = semanticModel ?? throw new ArgumentNullException(nameof(semanticModel));
        _targetAssembly = targetAssemblyOrNull;
        SyntaxNode[] code = targetAssemblyOrNull == null ? Array.Empty<SyntaxNode>() : nodes.ToArray();
        _nodes = code.Where(node => !NameofRules.IsInsideNameofArgument(node)).ToArray();
        _position = code.Length == 0 ? 0 : code[0].SpanStart;
        _typesOfTheLastCompile = new Lazy<ITypeSymbol[]>(FindTypesOfTheLastCompile);
    }

    /// <summary>
    /// The first added member that the code may mean where the worker sees another one, or null.
    /// </summary>
    internal ISymbol FindAddedInPlaceOfAnotherOrNull()
    {
        return _nodes
            .SelectMany(node => FindAddedBesideTheNamedOne(node)
                .Concat(FindAddedBesideTheOneThatTheCompilerCalls(node))
                .Concat(FindAddedBesideTheOneThatTakesAnElement(node)))
            .FirstOrDefault();
    }

    /// <summary>
    /// The added methods that the call may mean and that the worker does not see for it.
    /// </summary>
    internal IEnumerable<IMethodSymbol> FindAddedFor(InvocationExpressionSyntax invocation)
    {
        SimpleNameSyntax name = invocation.Expression switch
        {
            SimpleNameSyntax bare => bare,
            MemberAccessExpressionSyntax access => access.Name,
            MemberBindingExpressionSyntax binding => binding.Name,
            _ => null
        };
        if (_targetAssembly == null || name == null)
        {
            return Enumerable.Empty<IMethodSymbol>();
        }

        ISymbol seen = _semanticModel.GetSymbolInfo(name).Symbol;
        return FindAddedUnder(name.Identifier.ValueText, seen, IsCalledOnAValue(seen), TypesWorkedOnAt(name), PassesSuchAValue(name))
            .Where(added => MayMean(name, added) && !HasLostToAnExactMatch(name, added, seen))
            .OfType<IMethodSymbol>();
    }

    // Why not a use that the worker binds to nothing: it is redirected by its name, or the compile of
    // the patch reports it.
    private IEnumerable<ISymbol> FindAddedBesideTheNamedOne(SyntaxNode node)
    {
        if (node is not (SimpleNameSyntax or ElementAccessExpressionSyntax or ElementBindingExpressionSyntax)
            || _semanticModel.GetSymbolInfo(node).Symbol is not { ContainingType: not null } seen
            || seen is ITypeSymbol)
        {
            return Enumerable.Empty<ISymbol>();
        }

        return FindAddedUnder(seen.Name, seen, IsCalledOnAValue(seen), TypesWorkedOnAt(node), PassesSuchAValue(node))
            .Where(added => MayMean(node, added) && !HasLostToAnExactMatch(node, added, seen));
    }

    // Why by the name and the number of arguments alone: what the compiler calls has no form in the
    // source that could be bound again.
    private IEnumerable<ISymbol> FindAddedBesideTheOneThatTheCompilerCalls(SyntaxNode node)
    {
        return node is InitializerExpressionSyntax
            ? Enumerable.Empty<ISymbol>()
            : ImplicitCallTargets.FindCalledMethods(_semanticModel, node).SelectMany(called => FindAddedUnder(
                    (called.AssociatedSymbol ?? called).Name,
                    called,
                    called.IsExtensionMethod,
                    _typesOfTheLastCompile.Value,
                    alsoToEditedTypes: false)
                .Where(added => added is not IMethodSymbol method
                    || HiddenCandidateApplicability.MayTakeAsManyArguments(method, called)));
    }

    private IEnumerable<ISymbol> FindAddedBesideTheOneThatTakesAnElement(SyntaxNode node)
    {
        ITypeSymbol[] filled = node is InitializerExpressionSyntax initializer
            && UnnamedReceiver.FindFilledTypeOrNull(_semanticModel, initializer) is ITypeSymbol type
                ? new[] { type }
                : Array.Empty<ITypeSymbol>();
        return ImplicitCallTargets.FindAddCalls(_semanticModel, node)
            .Where(call => call.Method != null)
            .SelectMany(call => FindAddedUnder(
                    call.Method.Name,
                    call.Method,
                    call.Method.IsExtensionMethod,
                    filled,
                    HoldsSuchAValue(call.Arguments))
                .OfType<IMethodSymbol>()
                .Where(added => HiddenCandidateApplicability.MayTake(_semanticModel, call.Arguments, added, _targetAssembly)));
    }

    private bool MayMean(SyntaxNode node, ISymbol added)
    {
        // A method without a call, as for a delegate.
        if (added is IMethodSymbol method && HiddenCandidateApplicability.FindArgumentListOrNull(node) == null)
        {
            return _semanticModel.GetTypeInfo(AssignmentTargetRules.AccessedExpression(node)).ConvertedType
                    is not INamedTypeSymbol { DelegateInvokeMethod: IMethodSymbol invoke }
                || HiddenCandidateApplicability.MayTakeTypes(
                    _semanticModel,
                    invoke.Parameters.Select(parameter => parameter.Type).ToArray(),
                    method,
                    _targetAssembly);
        }

        return HiddenCandidateApplicability.MayApply(_semanticModel, node, added, _targetAssembly);
    }

    // Whether the worker sees an overload in the same class that takes each argument as just the type that
    // it has, which no other one does better. Why in the edited class as well: the edit may take it away.
    private bool HasLostToAnExactMatch(SyntaxNode node, ISymbol added, ISymbol seenOrNull)
    {
        return added is IMethodSymbol addedMethod
            && seenOrNull is IMethodSymbol seen
            && (EditedFormOrNull(seen.ContainingType) ?? seen.ContainingType) is INamedTypeSymbol edited
            && HaveTheSameDefinition(edited, added.ContainingType)
            && CompiledMemberMatcher.FindCompiledOrdinaryMethod(edited, seen.OriginalDefinition) != null
            && !AccessibilityRules.HaveTheSameSignature(seen.OriginalDefinition, addedMethod.OriginalDefinition)
            && HiddenCandidateApplicability.FindArgumentListOrNull(node) is BaseArgumentListSyntax passed
            && _semanticModel.GetOperation(passed.Parent) is IInvocationOperation call
            && call.Arguments.All(IsTakenAsItIs);
    }

    // Why not a type parameter, which the definition has, nor an 'in' parameter: an overload with the type
    // itself and by value is better. Nor one that is left out, which has no syntax: one without it is better.
    // Nor one with a name, which the edit may change, nor an interpolated string: its handler is better.
    private bool IsTakenAsItIs(IArgumentOperation argument)
    {
        return argument is { Parameter: { RefKind: RefKind.None } parameter }
            && argument.Syntax is ArgumentSyntax { NameColon: null } passed
            && !HiddenCandidateApplicability.HoldsAnInterpolatedString(passed.Expression)
            && SymbolEqualityComparer.Default.Equals(
                _semanticModel.GetTypeInfo(passed.Expression).Type, parameter.OriginalDefinition.Type);
    }

    private bool PassesSuchAValue(SyntaxNode node)
    {
        return HoldsSuchAValue(HiddenCandidateApplicability.FindArgumentsPassedAt(node));
    }

    private bool HoldsSuchAValue(IEnumerable<ExpressionSyntax> arguments)
    {
        return arguments.Any(argument =>
            CompiledCopyTypeMapper.HoldsAValueOfTheLastCompile(argument, _semanticModel, _targetAssembly));
    }

    private IEnumerable<ITypeSymbol> TypesWorkedOnAt(SyntaxNode node)
    {
        ExpressionSyntax receiver = HiddenMemberPickGuard.ReceiverExpressionOrNull(node);
        if (receiver != null && _semanticModel.GetTypeInfo(receiver).Type is ITypeSymbol type)
        {
            return new[] { type };
        }

        return UnnamedReceiver.FindTypeForNameOrNull(_semanticModel, node) is ITypeSymbol unnamed
            ? new[] { unnamed }
            : TypesAround(node);
    }

    private IEnumerable<ITypeSymbol> TypesAround(SyntaxNode node)
    {
        ISymbol around = _semanticModel.GetEnclosingSymbol(node.SpanStart);
        for (INamedTypeSymbol type = around as INamedTypeSymbol ?? around?.ContainingType; type != null; type = type.ContainingType)
        {
            yield return type;
        }
    }

    // What the edit adds under the name to the types and their bases. Why none beyond the type that
    // declares the seen member: what the edit adds further down does not hide it.
    private IEnumerable<ISymbol> FindAddedUnder(
        string name,
        ISymbol seenOrNull,
        bool seenIsExtension,
        IEnumerable<ITypeSymbol> types,
        bool alsoToEditedTypes)
    {
        return types.SelectMany(type =>
            {
                ITypeSymbol[] line = SelfAndBasesOf(type).ToArray();
                int declaring = seenOrNull == null || seenIsExtension
                    ? -1
                    : Array.FindIndex(line, part => HaveTheSameDefinition(part, seenOrNull.ContainingType));
                bool comesFromElsewhere = declaring < 0
                    && seenOrNull != null
                    && !seenIsExtension
                    && !type.AllInterfaces.Any(implemented => HaveTheSameDefinition(implemented, seenOrNull.ContainingType));
                INamedTypeSymbol[] edited = comesFromElsewhere
                    ? Array.Empty<INamedTypeSymbol>()
                    : line.Take(declaring < 0 ? line.Length : declaring + 1)
                        .Select(part => EditedFormOrNull(part) ?? (alsoToEditedTypes ? part as INamedTypeSymbol : null))
                        .Where(form => form != null)
                        .ToArray();
                return edited.SelectMany(form => form.GetMembers(name)).Concat(seenOrNull == null || seenIsExtension
                    ? edited.Append(EditedWholeOrNull(type)).SelectMany(form => FindExtensionMethods(form, name))
                    : Enumerable.Empty<ISymbol>());
            })
            .Where(added => IsAdded(added)
                && !IsSameMember(added, seenOrNull)
                && !(seenIsExtension && HasLostToTheSeenOne(added, seenOrNull)));
    }

    private IEnumerable<ISymbol> FindExtensionMethods(ITypeSymbol typeOrNull, string name)
    {
        return typeOrNull == null
            ? Enumerable.Empty<ISymbol>()
            : _semanticModel.LookupSymbols(_position, typeOrNull, name, includeReducedExtensionMethods: true)
                .Where(IsCalledOnAValue);
    }

    // Why beside the class and its bases: an extension method can take an array or a sequence of them.
    private ITypeSymbol EditedWholeOrNull(ITypeSymbol type)
    {
        return CompiledCopyTypeMapper.MentionsTypeTheRunDeclares(type, _semanticModel.Compilation, _targetAssembly)
            ? CompiledCopyTypeMapper.MapOrNull(type, _semanticModel.Compilation, _targetAssembly)
            : null;
    }

    // Whether the worker has compared the added extension method with the one that it sees, and rightly stays
    // with that one: it takes nothing but the value, and the added one takes whatever it takes. Why not in
    // the edited form of the types: a method that only takes that form was no candidate for the worker, and
    // the compiler may ask for it first. Why not for a call that names the class of the method: the value is
    // an argument there, which may convert to the type of either.
    private bool HasLostToTheSeenOne(ISymbol added, ISymbol seenOrNull)
    {
        return DefinitionOf(added) is IMethodSymbol { IsExtensionMethod: true } addedMethod
            && seenOrNull != null
            && DefinitionOf(seenOrNull) is IMethodSymbol { IsExtensionMethod: true, Parameters: { Length: 1 } } seenMethod
            && _semanticModel.Compilation.ClassifyCommonConversion(
                seenMethod.Parameters[0].Type, addedMethod.Parameters[0].Type).IsImplicit;
    }

    private static bool IsSameMember(ISymbol member, ISymbol otherOrNull)
    {
        return otherOrNull != null && SymbolEqualityComparer.Default.Equals(DefinitionOf(member), DefinitionOf(otherOrNull));
    }

    private static ISymbol DefinitionOf(ISymbol member)
    {
        return (member is IMethodSymbol method ? AccessibilityRules.UnreducedMethod(method) : member).OriginalDefinition;
    }

    private static bool IsCalledOnAValue(ISymbol member)
    {
        return member is IMethodSymbol { MethodKind: MethodKind.ReducedExtension };
    }

    private bool IsAdded(ISymbol member)
    {
        ISymbol declared = member switch
        {
            IPropertySymbol property => property.GetMethod ?? property.SetMethod,
            IMethodSymbol method => AccessibilityRules.UnreducedMethod(method),
            _ => member
        };

        // Why not one of a class that the edit adds as a whole: that class is compiled against the last
        // compile, so its extension methods take such a value.
        return member is not ITypeSymbol
            && !member.DeclaringSyntaxReferences.IsEmpty
            && IntroducedTypeAssemblies.FindRunningTypeOrNull(
                _semanticModel.Compilation, _targetAssembly, declared.ContainingType) is INamedTypeSymbol runningType
            && CompiledMemberMatcher.FindRunningMemberOrNull(runningType, declared.OriginalDefinition) == null;
    }

    private INamedTypeSymbol EditedFormOrNull(ITypeSymbol type)
    {
        return CompiledCopyTypeMapper.MapOrNull(type, _semanticModel.Compilation, _targetAssembly)
            is INamedTypeSymbol { DeclaringSyntaxReferences: { IsEmpty: false } } edited ? edited : null;
    }

    // Why not only the types of the expressions: a part of a pattern or of a sequence has none.
    private ITypeSymbol[] FindTypesOfTheLastCompile()
    {
        return _nodes.SelectMany(TypesAt)
            .SelectMany(PartsOf)
            .Distinct<ITypeSymbol>(SymbolEqualityComparer.Default)
            .Where(type => EditedWholeOrNull(type) != null || SelfAndBasesOf(type).Any(part => EditedFormOrNull(part) != null))
            .ToArray();
    }

    private IEnumerable<ITypeSymbol> TypesAt(SyntaxNode node)
    {
        ITypeSymbol own = node is ExpressionSyntax expression ? _semanticModel.GetTypeInfo(expression).Type : null;
        ITypeSymbol named = node is not SimpleNameSyntax ? null : _semanticModel.GetSymbolInfo(node).Symbol switch
        {
            IPropertySymbol property => property.Type,
            IFieldSymbol field => field.Type,
            _ => null
        };
        return ImplicitCallTargets.FindCalledMethods(_semanticModel, node)
            .SelectMany(called => called.Parameters.Select(parameter => parameter.Type).Append(called.ReturnType))
            .Append(own)
            .Append(named)
            .Where(type => type != null);
    }

    // The type and, as for the elements of a sequence, what it is made of.
    private static IEnumerable<ITypeSymbol> PartsOf(ITypeSymbol type)
    {
        return (type switch
        {
            IArrayTypeSymbol array => PartsOf(array.ElementType),
            INamedTypeSymbol named => named.TypeArguments.SelectMany(PartsOf),
            _ => Enumerable.Empty<ITypeSymbol>()
        }).Prepend(type);
    }

    private static IEnumerable<ITypeSymbol> SelfAndBasesOf(ITypeSymbol type)
    {
        for (ITypeSymbol current = type; current != null; current = current.BaseType)
        {
            yield return current;
        }
    }

    private static bool HaveTheSameDefinition(ITypeSymbol first, ITypeSymbol second)
    {
        return SymbolEqualityComparer.Default.Equals(first.OriginalDefinition, second.OriginalDefinition);
    }
}
