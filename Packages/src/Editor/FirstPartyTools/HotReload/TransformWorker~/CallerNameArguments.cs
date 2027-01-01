using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>
/// Writes out the names that the compiler fills in for [CallerMemberName] parameters. A shim runs
/// the edited code under a name of its own, so a name left out would be filled in with that one.
/// </summary>
internal sealed class CallerNameArguments
{
    private const string CallerMemberNameAttribute = "System.Runtime.CompilerServices.CallerMemberNameAttribute";

    private readonly SemanticModel _semanticModel;
    private readonly PatchBindingCompilation _patchBinding;
    private readonly AddedEventLookup _compiledTypes;

    internal CallerNameArguments(
        SemanticModel semanticModel,
        PatchBindingCompilation patchBinding,
        AddedEventLookup compiledTypes)
    {
        _semanticModel = semanticModel ?? throw new ArgumentNullException(nameof(semanticModel));
        _patchBinding = patchBinding ?? throw new ArgumentNullException(nameof(patchBinding));
        _compiledTypes = compiledTypes ?? throw new ArgumentNullException(nameof(compiledTypes));
    }

    /// <summary>The list of arguments with the names that the use it belongs to leaves out.</summary>
    internal ArgumentListSyntax AddToArguments(ArgumentListSyntax original, ArgumentListSyntax visited)
    {
        return visited.AddArguments(FindOmittedFrom(original));
    }

    /// <summary>The index arguments with the names that the element access leaves out.</summary>
    internal BracketedArgumentListSyntax AddToIndex(BracketedArgumentListSyntax original, BracketedArgumentListSyntax visited)
    {
        return visited.AddArguments(FindOmittedFrom(original));
    }

    /// <summary>
    /// The construction with the names that it leaves out when it has no list of arguments, as in
    /// 'new T { ... }'. One with a list takes them there.
    /// </summary>
    internal ObjectCreationExpressionSyntax AddToCreation(
        ObjectCreationExpressionSyntax original,
        ObjectCreationExpressionSyntax visited)
    {
        ArgumentSyntax[] names = original.ArgumentList == null
            ? FindOmitted(original, default)
            : Array.Empty<ArgumentSyntax>();
        return names.Length == 0 ? visited : visited.AddArgumentListArguments(names);
    }

    /// <summary>
    /// The initializer of a field or property with the names written out, for a patch that runs it
    /// outside that member. Null for null.
    /// </summary>
    internal ExpressionSyntax WriteOut(ExpressionSyntax initializer)
    {
        return (ExpressionSyntax)new InitializerRewriter(this).Visit(initializer);
    }

    private ArgumentSyntax[] FindOmittedFrom(BaseArgumentListSyntax list)
    {
        return list.Parent is ExpressionSyntax use
            ? FindOmitted(use, list.Arguments)
            : Array.Empty<ArgumentSyntax>();
    }

    // One argument for each such parameter that the use leaves out. None when a use with the names
    // would mean another overload.
    private ArgumentSyntax[] FindOmitted(ExpressionSyntax use, SeparatedSyntaxList<ArgumentSyntax> arguments)
    {
        UsedMember used = FindUsed(use);
        IParameterSymbol[] omitted = used.Parameters
            .Skip(CountGivenByPosition(arguments))
            .Where(parameter => TakesCallerName(parameter) && !arguments.Any(argument => IsNamed(argument, parameter)))
            .ToArray();
        if (omitted.Length == 0)
        {
            return Array.Empty<ArgumentSyntax>();
        }

        string callerName = CallerName(use);
        ArgumentSyntax[] asDeclared = omitted
            .Select(parameter => NameArgument(parameter.Name, parameter.Type, callerName))
            .ToArray();
        return MeansAnotherMember(used, use.SpanStart, asDeclared)
            ? Array.Empty<ArgumentSyntax>()
            : omitted
                .Select(parameter => NameArgument(RunningName(used.Symbol, parameter), parameter.Type, callerName))
                .ToArray();
    }

    // Why three ways: a method that the edited source offers together with its compiled copy binds to
    // nothing, and so does a non-public member of a file that the reload was not given, which only
    // the patch sees.
    private UsedMember FindUsed(ExpressionSyntax use)
    {
        ExpressionSyntax standalone = StandaloneExpression.FindOrNull(_semanticModel, use);
        ISymbol used = AccessibilityRules.ResolvedSymbolOrNull(_semanticModel, use);
        if (used != null)
        {
            return new UsedMember(_semanticModel, standalone, used, ParametersOf(used));
        }

        InvocationExpressionSyntax staticForm = use is InvocationExpressionSyntax call
            ? EditedExtensionCall.FindStaticFormOrNull(_semanticModel, call, standalone)
            : null;
        if (staticForm != null)
        {
            ISymbol method = MeaningOrNull(_semanticModel, use.SpanStart, staticForm);
            // The first parameter takes the receiver.
            return new UsedMember(_semanticModel, staticForm, method, ParametersOf(method).Skip(1));
        }

        SemanticModel patchModel = _patchBinding.ModelFor(_semanticModel.SyntaxTree);
        ISymbol usedByThePatch = patchModel.GetSymbolInfo(use).Symbol;
        return new UsedMember(patchModel, standalone, usedByThePatch, ParametersOf(usedByThePatch));
    }

    private static ISymbol MeaningOrNull(SemanticModel model, int position, ExpressionSyntax expression)
    {
        return model.GetSpeculativeSymbolInfo(position, expression, SpeculativeBindingOption.BindAsExpression).Symbol;
    }

    private static IEnumerable<IParameterSymbol> ParametersOf(ISymbol used)
    {
        return used switch
        {
            IPropertySymbol indexer => indexer.Parameters,
            IMethodSymbol method => method.Parameters,
            _ => Enumerable.Empty<IParameterSymbol>()
        };
    }

    // Why up to the last one without a name: a named argument may stand before it only in the place
    // of its own parameter.
    private static int CountGivenByPosition(SeparatedSyntaxList<ArgumentSyntax> arguments)
    {
        return arguments.LastIndexOf(argument => argument.NameColon == null) + 1;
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

    // Why a cast: the compiler converts the name to the type of the parameter that it fills, and a
    // string would also fit an overload that takes one.
    private static ArgumentSyntax NameArgument(string parameterName, ITypeSymbol parameterType, string callerName)
    {
        ExpressionSyntax name = SyntaxFactory.LiteralExpression(
            SyntaxKind.StringLiteralExpression,
            SyntaxFactory.Literal(callerName));
        ExpressionSyntax value = parameterType.SpecialType == SpecialType.System_String
            ? name
            : SyntaxFactory.CastExpression(
                SyntaxFactory.ParseTypeName(parameterType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)),
                name);
        string spelling = SyntaxFacts.GetKeywordKind(parameterName) == SyntaxKind.None
            ? parameterName
            : "@" + parameterName;
        return SyntaxFactory.Argument(
            SyntaxFactory.NameColon((IdentifierNameSyntax)SyntaxFactory.ParseName(spelling)),
            default,
            value);
    }

    // The name that the parameter has in the member that runs, which the edit may have renamed. A
    // member without a running one runs in the patch, as the edited source declares it.
    private string RunningName(ISymbol used, IParameterSymbol parameter)
    {
        IMethodSymbol edited = used is IPropertySymbol indexer
            ? indexer.GetMethod ?? indexer.SetMethod
            : AccessibilityRules.UnreducedMethod((IMethodSymbol)used);
        edited = edited.OriginalDefinition;
        if (edited.MethodKind == MethodKind.LocalFunction || edited.DeclaringSyntaxReferences.IsEmpty)
        {
            return parameter.Name;
        }

        INamedTypeSymbol compiledType = _compiledTypes.FindCompiledDeclaringTypeOrNull(edited.ContainingType);
        IMethodSymbol running = compiledType == null
            ? null
            : (IMethodSymbol)CompiledMemberMatcher.FindRunningMemberOrNull(compiledType, edited);
        int receivers = used is IMethodSymbol { ReducedFrom: not null } ? 1 : 0;
        return running == null ? parameter.Name : running.Parameters[parameter.Ordinal + receivers].Name;
    }

    // Why one whose meaning is not found counts as the same: leaving the name out is known to give
    // the name of the shim.
    private static bool MeansAnotherMember(UsedMember used, int position, ArgumentSyntax[] names)
    {
        ExpressionSyntax withNames = AddArgumentsOrNull(used.Model, used.Standalone, names);
        ISymbol meant = withNames == null ? null : MeaningOrNull(used.Model, position, withNames);
        return meant != null
            && !SymbolEqualityComparer.Default.Equals(meant.OriginalDefinition, used.Symbol.OriginalDefinition);
    }

    private static ExpressionSyntax AddArgumentsOrNull(
        SemanticModel model,
        ExpressionSyntax use,
        ArgumentSyntax[] names)
    {
        switch (use)
        {
            case InvocationExpressionSyntax call:
                return call.AddArgumentListArguments(names);
            case ElementAccessExpressionSyntax element:
                return element.AddArgumentListArguments(names);
            case ObjectCreationExpressionSyntax creation:
                return creation.WithInitializer(null).AddArgumentListArguments(names);
            case ImplicitObjectCreationExpressionSyntax creation when model.GetTypeInfo(creation).Type is { } type:
                return SyntaxFactory.ObjectCreationExpression(
                    SyntaxFactory.ParseTypeName(type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)),
                    creation.ArgumentList.AddArguments(names),
                    null);
            default:
                return null;
        }
    }

    // The name that the compiler gives: code in a lambda or a local function counts for the member
    // around it, an accessor for its property, an initializer for the field or property it belongs
    // to, an indexer under its name in metadata, and an explicit interface implementation without
    // the interface.
    private string CallerName(ExpressionSyntax use)
    {
        ISymbol member = _semanticModel.GetEnclosingSymbol(use.SpanStart);
        while (member is IMethodSymbol { MethodKind: MethodKind.AnonymousFunction or MethodKind.LocalFunction })
        {
            member = member.ContainingSymbol;
        }

        ISymbol named = (member as IMethodSymbol)?.AssociatedSymbol
            ?? (member as IFieldSymbol)?.AssociatedSymbol
            ?? member;
        string name = named is IPropertySymbol { IsIndexer: true } ? named.MetadataName : named.Name;
        return name.Substring(name.LastIndexOf('.') + 1);
    }

    // What a use means, the model that tells it, and the parameters that its arguments fill.
    private sealed class UsedMember
    {
        internal UsedMember(
            SemanticModel model,
            ExpressionSyntax standalone,
            ISymbol symbol,
            IEnumerable<IParameterSymbol> parameters)
        {
            Model = model;
            Standalone = standalone;
            Symbol = symbol;
            Parameters = parameters;
        }

        internal SemanticModel Model { get; }

        // The use in a form that the model can be asked about, or null when there is none.
        internal ExpressionSyntax Standalone { get; }

        internal ISymbol Symbol { get; }

        internal IEnumerable<IParameterSymbol> Parameters { get; }
    }

    private sealed class InitializerRewriter : CSharpSyntaxRewriter
    {
        private readonly CallerNameArguments _callerNames;

        internal InitializerRewriter(CallerNameArguments callerNames)
        {
            _callerNames = callerNames;
        }

        public override SyntaxNode VisitArgumentList(ArgumentListSyntax node)
        {
            return _callerNames.AddToArguments(node, (ArgumentListSyntax)base.VisitArgumentList(node));
        }

        public override SyntaxNode VisitBracketedArgumentList(BracketedArgumentListSyntax node)
        {
            return _callerNames.AddToIndex(node, (BracketedArgumentListSyntax)base.VisitBracketedArgumentList(node));
        }

        public override SyntaxNode VisitObjectCreationExpression(ObjectCreationExpressionSyntax node)
        {
            return _callerNames.AddToCreation(node, (ObjectCreationExpressionSyntax)base.VisitObjectCreationExpression(node));
        }
    }
}
