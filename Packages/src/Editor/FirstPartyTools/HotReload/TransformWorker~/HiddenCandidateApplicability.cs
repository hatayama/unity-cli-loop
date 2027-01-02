using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>
/// What: a rough answer to whether the arguments of a call, construction or indexer access could
/// fit a candidate member, for a use the binding resolved to nothing (its candidates are then every
/// member of the name) or a private member of a compiled type the run was not given. A candidate an
/// argument cannot convert to can never be what the patch calls.
/// Anything it cannot tell (a ref or error-typed argument, a params parameter, a parameter type it
/// cannot map) counts as fitting, so a caller that refuses fitting candidates fails closed.
/// </summary>
internal static class HiddenCandidateApplicability
{
    /// <summary>
    /// What: false only when the use's arguments are too few or too many for the candidate's
    /// parameters, or an argument cannot convert to the candidate's parameter in its position or of its
    /// name.
    /// </summary>
    internal static bool MayApply(
        SemanticModel enforcingModel,
        SyntaxNode node,
        ISymbol candidate,
        IAssemblySymbol targetAssembly)
    {
        ImmutableArray<IParameterSymbol> parameters = ParametersOf(candidate);
        if (parameters.IsDefault)
        {
            return true;
        }

        return MayApplyToParameters(enforcingModel, node, ShapesOf(parameters), targetAssembly);
    }

    /// <summary>
    /// What: MayApply for a call that the source does not write out, such as the one of Add for an
    /// element of a collection initializer.
    /// </summary>
    internal static bool MayTake(
        SemanticModel semanticModel,
        IReadOnlyList<ExpressionSyntax> arguments,
        IMethodSymbol candidate,
        IAssemblySymbol targetAssembly)
    {
        IReadOnlyList<CandidateParameter> parameters = candidate.DeclaringSyntaxReferences.IsEmpty
            ? CompiledShapesOf(candidate.Parameters, semanticModel.Compilation, targetAssembly)
            : ShapesOf(candidate.Parameters);
        return MayTakeArguments(
            semanticModel,
            arguments.Select(argument => new PassedArgument(argument, null, false)).ToArray(),
            parameters,
            targetAssembly);
    }

    /// <summary>
    /// What: MayApply for a method of which a delegate is made, with the types that the delegate passes.
    /// </summary>
    internal static bool MayTakeTypes(
        SemanticModel semanticModel,
        IReadOnlyList<ITypeSymbol> types,
        IMethodSymbol candidate,
        IAssemblySymbol targetAssembly)
    {
        return types.Count == candidate.Parameters.Length
            && types.Zip(candidate.Parameters, (type, parameter) => MayConvert(semanticModel, type, parameter.Type, targetAssembly))
                .All(converts => converts);
    }

    /// <summary>
    /// What: whether the candidate takes as many arguments as the compiler passes where it calls the other
    /// method. One that it may leave out counts both ways.
    /// </summary>
    // Why without the first parameter of an extension method: that one is the value itself. The candidate
    // comes in the form that leaves it out.
    internal static bool MayTakeAsManyArguments(IMethodSymbol candidate, IMethodSymbol called)
    {
        int mostPassed = called.Parameters.Length - (called.IsExtensionMethod ? 1 : 0);
        int leastPassed = mostPassed - called.Parameters.Count(parameter => parameter.IsOptional || parameter.IsParams);
        return Enumerable.Range(leastPassed, mostPassed - leastPassed + 1)
            .Any(count => FitsTheArgumentCount(count, ShapesOf(candidate.Parameters)));
    }

    /// <summary>
    /// What: MayApply for the parameters of a member of a compiled type. Where they name the compiled copy
    /// of a type that the run declares, an argument has to convert to the run's declaration.
    /// </summary>
    internal static bool MayApplyToCompiledParameters(
        SemanticModel patchModel,
        SyntaxNode node,
        IEnumerable<IParameterSymbol> parameters,
        IAssemblySymbol targetAssembly)
    {
        return MayApplyToParameters(
            patchModel,
            node,
            CompiledShapesOf(parameters, patchModel.Compilation, targetAssembly),
            targetAssembly);
    }

    /// <summary>
    /// The arguments in the list of the call, construction or indexer access that the node is or names.
    /// </summary>
    internal static IEnumerable<ExpressionSyntax> FindArgumentsPassedAt(SyntaxNode node)
    {
        return FindArgumentListOrNull(node)?.Arguments.Select(argument => argument.Expression)
            ?? Enumerable.Empty<ExpressionSyntax>();
    }

    private static CandidateParameter[] ShapesOf(IEnumerable<IParameterSymbol> parameters)
    {
        return parameters
            .Select(parameter => new CandidateParameter(parameter.Name, parameter.Type, parameter.IsOptional, parameter.IsParams))
            .ToArray();
    }

    private static CandidateParameter[] CompiledShapesOf(
        IEnumerable<IParameterSymbol> parameters,
        Compilation compilation,
        IAssemblySymbol targetAssembly)
    {
        return parameters
            .Select(parameter => new CandidateParameter(
                parameter.Name,
                CompiledCopyTypeMapper.MapOrNull(parameter.Type, compilation, targetAssembly),
                parameter.IsOptional,
                parameter.IsParams))
            .ToArray();
    }

    // Why a list in the source alone can say no: without one, as for a field, any candidate may be meant.
    // Why the caller passes the enforcing binding: with accessibility ignored, an argument of a BCL type
    // a referenced assembly also declares internally (Memory<T>) has no type, while Unity's binding gives
    // it one.
    private static bool MayApplyToParameters(
        SemanticModel enforcingModel,
        SyntaxNode node,
        IReadOnlyList<CandidateParameter> parameters,
        IAssemblySymbol targetAssembly)
    {
        BaseArgumentListSyntax argumentList = FindArgumentListOrNull(node);
        if (argumentList == null)
        {
            return true;
        }

        PassedArgument[] arguments = argumentList.Arguments
            .Select(argument => new PassedArgument(
                argument.Expression,
                argument.NameColon?.Name.Identifier.ValueText,
                !argument.RefKindKeyword.IsKind(SyntaxKind.None)))
            .ToArray();
        return MayTakeArguments(enforcingModel, arguments, parameters, targetAssembly);
    }

    private static bool MayTakeArguments(
        SemanticModel enforcingModel,
        IReadOnlyList<PassedArgument> arguments,
        IReadOnlyList<CandidateParameter> parameters,
        IAssemblySymbol targetAssembly)
    {
        return FitsTheArgumentCount(arguments.Count, parameters)
            && arguments.Select((argument, index) => MayPass(enforcingModel, argument, index, parameters, targetAssembly))
                .All(passes => passes);
    }

    private static bool MayPass(
        SemanticModel enforcingModel,
        PassedArgument argument,
        int index,
        IReadOnlyList<CandidateParameter> parameters,
        IAssemblySymbol targetAssembly)
    {
        // Why the last one beyond the end: a params parameter takes all that is left.
        CandidateParameter[] taking = argument.NameOrNull == null
            ? new[] { parameters[System.Math.Min(index, parameters.Count - 1)] }
            : parameters.Where(parameter => parameter.Name == argument.NameOrNull).ToArray();
        return taking.Any(parameter => MayConvertTo(enforcingModel, argument, parameter, targetAssembly));
    }

    private static bool MayConvertTo(
        SemanticModel enforcingModel,
        PassedArgument argument,
        CandidateParameter parameter,
        IAssemblySymbol targetAssembly)
    {
        // Why a params parameter takes any: the argument may be its element, which does not convert to
        // the array type the parameter has.
        if (argument.IsByReference || parameter.IsParams || parameter.TypeOrNull == null)
        {
            return true;
        }

        // Why the expression rather than its type: a constant converts to a narrower integral type,
        // null to any reference type, and a lambda to a delegate type, none of which the type says.
        ITypeSymbol argumentType = enforcingModel.GetTypeInfo(argument.Expression).Type;
        if (argumentType is { TypeKind: TypeKind.Error }
            || HoldsAnInterpolatedString(argument.Expression) && IsInterpolatedStringHandler(parameter.TypeOrNull)
            || enforcingModel.ClassifyConversion(argument.Expression, parameter.TypeOrNull).IsImplicit)
        {
            return true;
        }

        // Why again for a value of an edited type that comes from a file outside the reload: the worker
        // takes it for one of another type, and the patch does not.
        return CompiledCopyTypeMapper.HoldsAValueOfTheLastCompile(argument.Expression, enforcingModel, targetAssembly)
            && (argumentType == null || MayConvert(enforcingModel, argumentType, parameter.TypeOrNull, targetAssembly));
    }

    internal static bool HoldsAnInterpolatedString(ExpressionSyntax expression)
    {
        return expression.DescendantNodesAndSelf().OfType<InterpolatedStringExpressionSyntax>().Any();
    }

    // Why apart from the conversions: the binding does not tell this one for a string that is bound already.
    private static bool IsInterpolatedStringHandler(ITypeSymbol type)
    {
        return type.GetAttributes().Any(attribute =>
            attribute.AttributeClass?.ToDisplayString() == "System.Runtime.CompilerServices.InterpolatedStringHandlerAttribute");
    }

    // Why a type that has no form in the use's compilation may convert: what it is there is not known.
    private static bool MayConvert(
        SemanticModel semanticModel,
        ITypeSymbol from,
        ITypeSymbol to,
        IAssemblySymbol targetAssembly)
    {
        return semanticModel.Compilation.ClassifyCommonConversion(from, to).IsImplicit
            || CompiledCopyTypeMapper.SelfBasesAndInterfacesOf(from)
                .Where(part => CompiledCopyTypeMapper.MentionsTypeTheRunDeclares(part, semanticModel.Compilation, targetAssembly))
                .Any(part => CompiledCopyTypeMapper.MapOrNull(part, semanticModel.Compilation, targetAssembly) is not ITypeSymbol edited
                    || semanticModel.Compilation.ClassifyCommonConversion(edited, to).IsImplicit);
    }

    // Why a params parameter takes any count from the required ones up: in its expanded form it
    // takes zero or more elements, and in its normal form one array.
    // Why optional parameters only lower the minimum: an argument left out takes the default value,
    // while every argument still needs a parameter of its own.
    private static bool FitsTheArgumentCount(int argumentCount, IReadOnlyList<CandidateParameter> parameters)
    {
        int requiredCount = 0;
        bool endsWithParams = false;
        foreach (CandidateParameter parameter in parameters)
        {
            if (parameter.IsParams)
            {
                endsWithParams = true;
                continue;
            }

            if (!parameter.IsOptional)
            {
                requiredCount++;
            }
        }

        if (argumentCount < requiredCount)
        {
            return false;
        }

        return endsWithParams || argumentCount <= parameters.Count;
    }

    // Why the reduced form as given: a candidate of a call written as 'value.Name(...)' comes already
    // reduced, so its parameters start after the receiver, as the argument list does.
    private static ImmutableArray<IParameterSymbol> ParametersOf(ISymbol candidate)
    {
        if (candidate is IMethodSymbol method)
        {
            return method.Parameters;
        }

        if (candidate is IPropertySymbol property && property.IsIndexer)
        {
            return property.Parameters;
        }

        return default;
    }

    // Why the parent invocation for a name or member access: every node of 'value.Name(...)' reports
    // the same candidates, and only the invocation holds the arguments.
    // Why not for other callees: an indexer access or a call that returns a delegate is invoked by
    // its parent, but its own candidates take the arguments it holds itself.
    internal static BaseArgumentListSyntax FindArgumentListOrNull(SyntaxNode node)
    {
        SyntaxNode callee = node;
        if (callee is SimpleNameSyntax name
            && ((name.Parent is MemberAccessExpressionSyntax nameAccess && nameAccess.Name == name)
                || (name.Parent is MemberBindingExpressionSyntax nameBinding && nameBinding.Name == name)))
        {
            callee = name.Parent;
        }

        if ((callee is SimpleNameSyntax || callee is MemberAccessExpressionSyntax || callee is MemberBindingExpressionSyntax)
            && callee.Parent is InvocationExpressionSyntax parentInvocation
            && parentInvocation.Expression == callee)
        {
            return parentInvocation.ArgumentList;
        }

        return callee is InvocationExpressionSyntax
            or BaseObjectCreationExpressionSyntax
            or ElementAccessExpressionSyntax
            or ElementBindingExpressionSyntax
            ? callee.ChildNodes().OfType<BaseArgumentListSyntax>().FirstOrDefault()
            : null;
    }
}

/// <summary>
/// What: one argument as the applicability check reads it.
/// </summary>
internal readonly struct PassedArgument
{
    internal PassedArgument(ExpressionSyntax expression, string nameOrNull, bool isByReference)
    {
        Expression = expression;
        NameOrNull = nameOrNull;
        IsByReference = isByReference;
    }

    internal ExpressionSyntax Expression { get; }

    internal string NameOrNull { get; }

    internal bool IsByReference { get; }
}

/// <summary>
/// What: one parameter of a candidate as the applicability check reads it. A null type stands for a
/// parameter type that could not be expressed in the use's compilation, which takes any argument.
/// </summary>
internal readonly struct CandidateParameter
{
    internal CandidateParameter(string name, ITypeSymbol typeOrNull, bool isOptional, bool isParams)
    {
        Name = name;
        TypeOrNull = typeOrNull;
        IsOptional = isOptional;
        IsParams = isParams;
    }

    internal string Name { get; }

    internal ITypeSymbol TypeOrNull { get; }

    internal bool IsOptional { get; }

    internal bool IsParams { get; }
}
