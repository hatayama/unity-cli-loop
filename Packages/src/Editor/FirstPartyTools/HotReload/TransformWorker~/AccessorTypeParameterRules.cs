using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;
using io.github.hatayama.UnityCliLoop.FirstPartyTools;

/// <summary>
/// Refuses accessor uses that depend on a type parameter of a generic local function. Generic types
/// and generic methods are refused as a whole, so a local function is the only place left where a
/// body can have a type parameter.
/// </summary>
internal static class AccessorTypeParameterRules
{
    /// <summary>
    /// The reason an accessor cannot have <paramref name="signatureType"/> in its signature because
    /// of a type parameter in it, or null. The accessor is a field of the shim class, where the type
    /// parameters of a local function do not exist.
    /// </summary>
    internal static WorkerReason FindSignatureRejectReasonOrNull(ITypeSymbol signatureType)
    {
        ITypeParameterSymbol typeParameter = FindTypeParameterOrNull(signatureType);
        return typeParameter == null ? null : Describe(typeParameter);
    }

    /// <summary>
    /// The reason a use that an accessor would stand for cannot hand its instance to one, or null.
    /// An interface member used on a type parameter that may be a struct acts on the variable
    /// itself, while an accessor takes the interface and would act on a boxed copy.
    /// </summary>
    internal static WorkerReason FindReceiverRejectReasonOrNull(SemanticModel semanticModel, SyntaxNode use)
    {
        if (UsedMember(use) is not MemberAccessExpressionSyntax memberAccess
            || semanticModel.GetTypeInfo(memberAccess.Expression).Type is not ITypeParameterSymbol typeParameter
            || typeParameter.IsReferenceType
            || IsValueOfItsOwn(semanticModel, memberAccess.Expression))
        {
            return null;
        }

        // Why not an extension method: its receiver is an argument, which C# boxes as well.
        return AccessibilityRules.BoundSymbolOrNull(semanticModel, use) is IMethodSymbol { MethodKind: MethodKind.ReducedExtension }
            ? null
            : Describe(typeParameter);
    }

    // What: whether the expression makes a new value instead of naming a variable, so that a boxed
    // copy of it is all that the use could change anyway.
    private static bool IsValueOfItsOwn(SemanticModel semanticModel, ExpressionSyntax expression)
    {
        return semanticModel.GetOperation(expression) switch
        {
            IInvocationOperation invocation => invocation.TargetMethod.RefKind == RefKind.None,
            IDefaultValueOperation => true,
            ITypeParameterObjectCreationOperation => true,
            _ => false
        };
    }

    private static ExpressionSyntax UsedMember(SyntaxNode use)
    {
        return use switch
        {
            InvocationExpressionSyntax invocation => invocation.Expression,
            AssignmentExpressionSyntax assignment => AssignmentTargetRules.Unparenthesized(assignment.Left),
            _ => use as ExpressionSyntax
        };
    }

    private static ITypeParameterSymbol FindTypeParameterOrNull(ITypeSymbol type)
    {
        if (type is ITypeParameterSymbol typeParameter)
        {
            return typeParameter;
        }

        if (type is IArrayTypeSymbol array)
        {
            return FindTypeParameterOrNull(array.ElementType);
        }

        if (type is not INamedTypeSymbol namedType)
        {
            return null;
        }

        foreach (ITypeSymbol typeArgument in namedType.TypeArguments)
        {
            ITypeParameterSymbol found = FindTypeParameterOrNull(typeArgument);
            if (found != null)
            {
                return found;
            }
        }

        // Why the outer types too: in Outer<T>.Inner the type parameter stands on the outer type.
        return FindTypeParameterOrNull(namedType.ContainingType);
    }

    private static WorkerReason Describe(ITypeParameterSymbol typeParameter)
    {
        return WorkerReason.Of(HotReloadWorkerReasonCode.AccessorLocalFunctionTypeParameterNoShape, typeParameter.Name);
    }
}
