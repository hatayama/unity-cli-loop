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
using io.github.hatayama.UnityCliLoop.FirstPartyTools;

/// <summary>
/// What: one Harmony accessor delegate field plus the statements that bind it in __BindAccessors.
/// </summary>
internal sealed class AccessorEntry
{
    // What the largest Func and Action take.
    private const int MaxDelegateParameterCount = 16;

    public AccessorKind Kind { get; private set; }

    public string RegistryKey { get; private set; }

    public string DelegateFieldName { get; private set; }

    public IFieldSymbol FieldSymbol { get; private set; }

    public IMethodSymbol MethodSymbol { get; private set; }

    public IPropertySymbol PropertySymbol { get; private set; }

    public IEventSymbol EventSymbol { get; private set; }

    public static AccessorEntry ForField(
        IFieldSymbol fieldSymbol,
        string delegateFieldName,
        string registryKey)
    {
        return new AccessorEntry
        {
            Kind = AccessorKind.FieldRef,
            RegistryKey = registryKey,
            DelegateFieldName = delegateFieldName,
            FieldSymbol = fieldSymbol
        };
    }

    public static AccessorEntry ForMethod(
        IMethodSymbol methodSymbol,
        string delegateFieldName,
        string registryKey)
    {
        return new AccessorEntry
        {
            Kind = AccessorKind.MethodDelegate,
            RegistryKey = registryKey,
            DelegateFieldName = delegateFieldName,
            MethodSymbol = methodSymbol
        };
    }

    public static AccessorEntry ForPropertyGetter(
        IPropertySymbol propertySymbol,
        string delegateFieldName,
        string registryKey)
    {
        return new AccessorEntry
        {
            Kind = AccessorKind.PropertyGetter,
            RegistryKey = registryKey,
            DelegateFieldName = delegateFieldName,
            PropertySymbol = propertySymbol
        };
    }

    public static AccessorEntry ForPropertySetter(
        IPropertySymbol propertySymbol,
        string delegateFieldName,
        string registryKey)
    {
        return new AccessorEntry
        {
            Kind = AccessorKind.PropertySetter,
            RegistryKey = registryKey,
            DelegateFieldName = delegateFieldName,
            PropertySymbol = propertySymbol
        };
    }

    /// <summary>
    /// What: a FieldRef onto the compiler-generated backing field of a field-like event. The
    /// backing field shares the event's name and stays private after publicizing, so the shim
    /// reaches it by name through Harmony rather than by referencing the member.
    /// </summary>
    public static AccessorEntry ForEventBackingField(
        IEventSymbol eventSymbol,
        string delegateFieldName,
        string registryKey)
    {
        return new AccessorEntry
        {
            Kind = AccessorKind.EventBackingFieldRef,
            RegistryKey = registryKey,
            DelegateFieldName = delegateFieldName,
            EventSymbol = eventSymbol
        };
    }

    /// <summary>
    /// What: the reason the accessor cannot name a type of its signature, or false when it can.
    /// <paramref name="targetAssembly"/> is the compiled patch target read with every member
    /// visible, or null when the run could not read it.
    /// </summary>
    public bool TryGetVisibilityFailure(IAssemblySymbol targetAssembly, out WorkerReason reason)
    {
        bool allowsNonPublicClass = AllowsNonPublicDeclaringClass(targetAssembly)
            && NonPublicExtensionClassBind.IsCompiledIn(MethodSymbol, targetAssembly);
        foreach (ITypeSymbol typeSymbol in EnumerateSignatureTypes())
        {
            if (allowsNonPublicClass && SymbolEqualityComparer.Default.Equals(typeSymbol, MethodSymbol.ContainingType))
            {
                continue;
            }

            reason = AccessorTypeParameterRules.FindSignatureRejectReasonOrNull(typeSymbol);
            if (reason != null)
            {
                return true;
            }

            if (!AccessibilityRules.IsExternallyVisibleType(typeSymbol))
            {
                reason = WorkerReason.Of(
                    HotReloadWorkerReasonCode.AccessorSignatureTypeNotVisible,
                    typeSymbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat));
                return true;
            }
        }

        reason = null;
        return false;
    }

    /// <summary>
    /// What: the reason no delegate can carry this accessor, or null when one can. It would fail the
    /// shim compile, and with it every other edit of the file.
    /// </summary>
    public WorkerReason FindDelegateShapeRejectReasonOrNull()
    {
        if (EnumerateDelegateTypeArguments().Any(type => type.IsRefLikeType))
        {
            return WorkerReason.Of(HotReloadWorkerReasonCode.AccessorRefLikeSignatureNoShape);
        }

        IMethodSymbol called = CalledMethodOrNull();
        return called != null && EnumerateDelegateParameterTypes(called).Count > MaxDelegateParameterCount
            ? WorkerReason.Of(HotReloadWorkerReasonCode.AccessorTooManyParametersNoShape)
            : null;
    }

    private IEnumerable<ITypeSymbol> EnumerateDelegateTypeArguments()
    {
        IMethodSymbol called = CalledMethodOrNull();
        if (called == null)
        {
            return new[] { Kind == AccessorKind.FieldRef ? FieldSymbol.Type : EventSymbol.Type };
        }

        List<ITypeSymbol> types = EnumerateDelegateParameterTypes(called);
        if (!called.ReturnsVoid)
        {
            types.Add(called.ReturnType);
        }

        return types;
    }

    // The method that the delegate calls, or null for an accessor that refers to a field.
    private IMethodSymbol CalledMethodOrNull()
    {
        return Kind switch
        {
            AccessorKind.MethodDelegate => MethodSymbol,
            AccessorKind.PropertyGetter => PropertySymbol.GetMethod,
            AccessorKind.PropertySetter => PropertySymbol.SetMethod,
            _ => null
        };
    }

    private bool AllowsNonPublicDeclaringClass(IAssemblySymbol targetAssembly)
    {
        return Kind == AccessorKind.MethodDelegate && NonPublicExtensionClassBind.AllowsNonPublicClass(MethodSymbol, targetAssembly);
    }

    public IEnumerable<ITypeSymbol> EnumerateSignatureTypes()
    {
        // Bind statements name ContainingType through typeof, including for static members;
        // TryGetVisibilityFailure allows it only for an extension method of a non-public class.
        switch (Kind)
        {
            case AccessorKind.FieldRef:
                yield return FieldSymbol.ContainingType;
                yield return FieldSymbol.Type;
                yield break;
            case AccessorKind.MethodDelegate:
                yield return MethodSymbol.ContainingType;
                foreach (IParameterSymbol parameter in MethodSymbol.Parameters)
                {
                    yield return parameter.Type;
                }

                if (!MethodSymbol.ReturnsVoid)
                {
                    yield return MethodSymbol.ReturnType;
                }

                yield break;
            case AccessorKind.PropertyGetter:
            case AccessorKind.PropertySetter:
                yield return PropertySymbol.ContainingType;
                yield return PropertySymbol.Type;
                yield break;
            case AccessorKind.EventBackingFieldRef:
                yield return EventSymbol.ContainingType;
                yield return EventSymbol.Type;
                yield break;
        }
    }

    public FieldDeclarationSyntax EmitFieldDeclaration()
    {
        TypeSyntax fieldType = SyntaxFactory.ParseTypeName(BuildDelegateTypeDisplayString());
        return SyntaxFactory.FieldDeclaration(
                SyntaxFactory.VariableDeclaration(fieldType)
                    .WithVariables(
                        SyntaxFactory.SingletonSeparatedList(
                            SyntaxFactory.VariableDeclarator(DelegateFieldName))))
            .WithModifiers(
                SyntaxFactory.TokenList(
                    SyntaxFactory.Token(SyntaxKind.PublicKeyword),
                    SyntaxFactory.Token(SyntaxKind.StaticKeyword)));
    }

    /// <summary>
    /// What: the statement that binds this accessor.
    /// </summary>
    /// <remarks>
    /// Why typeof also for an extension method of a non-public class: the shim compiles against
    /// publicized references, and the Editor's Mono runtime does not check type access on the
    /// ldtoken, so typeof of a top-level internal class binds (measured, every supported Editor is
    /// Mono). On a runtime that did check it, the bind would throw in __BindAccessors, before any
    /// patch is applied, not after the method was reported patched. ADR 0010
    /// (docs/adr/0010-hot-reload-internal-introduced-types.md) reopens Mono-only behavior when the
    /// Editor moves to CoreCLR. Known limit: when a referenced assembly declares a public type with
    /// the full name of the class (the target compiles with CS0436 and its own class wins), the
    /// typeof is ambiguous in the shim compile (CS0433), so the file's entries are dropped and
    /// recompiled, or the file fails; it never binds the wrong class. A public class has the same
    /// limit.
    /// </remarks>
    public StatementSyntax EmitBindStatement()
    {
        string statement = Kind switch
        {
            AccessorKind.FieldRef => BuildFieldRefBindStatement(),
            AccessorKind.MethodDelegate => BuildMethodDelegateBindStatement(
                MethodSymbol.Name,
                MethodSymbol,
                "typeof(" + TypeDisplay(MethodSymbol.ContainingType) + ")"),
            AccessorKind.PropertyGetter => BuildMethodDelegateBindStatement(
                PropertySymbol.GetMethod.Name,
                PropertySymbol.GetMethod,
                "typeof(" + TypeDisplay(PropertySymbol.ContainingType) + ")"),
            AccessorKind.PropertySetter => BuildMethodDelegateBindStatement(
                PropertySymbol.SetMethod.Name,
                PropertySymbol.SetMethod,
                "typeof(" + TypeDisplay(PropertySymbol.ContainingType) + ")"),
            AccessorKind.EventBackingFieldRef => BuildBackingFieldRefBindStatement(
                EventSymbol.ContainingType,
                EventSymbol.Type,
                EventSymbol.Name,
                EventSymbol.IsStatic),
            _ => throw new InvalidOperationException("Unknown accessor kind.")
        };

        return SyntaxFactory.ParseStatement(statement);
    }

    private string BuildDelegateTypeDisplayString()
    {
        switch (Kind)
        {
            case AccessorKind.FieldRef:
                return BuildFieldRefTypeDisplayString(
                    FieldSymbol.ContainingType,
                    FieldSymbol.Type,
                    FieldSymbol.IsStatic);
            case AccessorKind.MethodDelegate:
                return BuildFuncOrActionType(MethodSymbol);
            case AccessorKind.PropertyGetter:
                return BuildFuncOrActionType(PropertySymbol.GetMethod);
            case AccessorKind.PropertySetter:
                return BuildFuncOrActionType(PropertySymbol.SetMethod);
            case AccessorKind.EventBackingFieldRef:
                return BuildFieldRefTypeDisplayString(
                    EventSymbol.ContainingType,
                    EventSymbol.Type,
                    EventSymbol.IsStatic);
            default:
                throw new InvalidOperationException("Unknown accessor kind.");
        }
    }

    private static string BuildFuncOrActionType(IMethodSymbol methodSymbol)
    {
        List<string> typeArguments = new List<string>();
        foreach (ITypeSymbol parameterType in EnumerateDelegateParameterTypes(methodSymbol))
        {
            typeArguments.Add(TypeDisplay(parameterType));
        }

        if (methodSymbol.ReturnsVoid)
        {
            if (typeArguments.Count == 0)
            {
                return "global::System.Action";
            }

            return "global::System.Action<" + string.Join(", ", typeArguments) + ">";
        }

        typeArguments.Add(TypeDisplay(methodSymbol.ReturnType));
        return "global::System.Func<" + string.Join(", ", typeArguments) + ">";
    }

    private string BuildFieldRefBindStatement()
    {
        return BuildBackingFieldRefBindStatement(
            FieldSymbol.ContainingType,
            FieldSymbol.Type,
            FieldSymbol.Name,
            FieldSymbol.IsStatic);
    }

    private static string BuildFieldRefTypeDisplayString(
        INamedTypeSymbol containingType,
        ITypeSymbol fieldType,
        bool isStatic)
    {
        if (isStatic)
        {
            return "global::HarmonyLib.AccessTools.FieldRef<" + TypeDisplay(fieldType) + ">";
        }

        return "global::HarmonyLib.AccessTools.FieldRef<"
            + TypeDisplay(containingType) + ", " + TypeDisplay(fieldType) + ">";
    }

    private string BuildBackingFieldRefBindStatement(
        INamedTypeSymbol containingType,
        ITypeSymbol fieldType,
        string fieldName,
        bool isStatic)
    {
        if (isStatic)
        {
            // Why FieldInfo: the Type+name StaticFieldRefAccess overloads return ref F,
            // not a FieldRef`1 that __BindAccessors can store.
            return DelegateFieldName + " = global::HarmonyLib.AccessTools.StaticFieldRefAccess<"
                + TypeDisplay(fieldType)
                + ">(global::HarmonyLib.AccessTools.Field(typeof("
                + TypeDisplay(containingType) + "), \""
                + EscapeStringLiteral(fieldName) + "\"));";
        }

        return DelegateFieldName + " = global::HarmonyLib.AccessTools.FieldRefAccess<"
            + TypeDisplay(containingType) + ", "
            + TypeDisplay(fieldType) + ">(\""
            + EscapeStringLiteral(fieldName) + "\");";
    }

    private string BuildMethodDelegateBindStatement(
        string metadataName,
        IMethodSymbol methodSymbol,
        string declaringTypeExpression)
    {
        string delegateType = BuildFuncOrActionType(methodSymbol);
        List<ITypeSymbol> delegateParameterTypes = EnumerateDelegateParameterTypes(methodSymbol);
        // AccessTools.Method matches metadata parameters only; the instance receiver is not one.
        IReadOnlyList<ITypeSymbol> methodLookupTypes = methodSymbol.IsStatic
            ? delegateParameterTypes
            : delegateParameterTypes.GetRange(1, delegateParameterTypes.Count - 1);
        string typeArray = BuildTypeArrayLiteral(methodLookupTypes);
        // Why Harmony's default of a virtual call stands for every instance member, as it does for the
        // C# compiler: an override is dispatched, a non-virtual member is still the exact method, and
        // the members of an interface bind no other way.
        string bound = "global::HarmonyLib.AccessTools.MethodDelegate<"
            + delegateType + ">(global::HarmonyLib.AccessTools.Method("
            + declaringTypeExpression + ", \"" + EscapeStringLiteral(metadataName) + "\", "
            + typeArray + "))";
        return methodSymbol.IsStatic
            ? DelegateFieldName + " = " + bound + ";"
            : BuildInstanceCheckedBind(delegateType, bound, delegateParameterTypes.Count, methodSymbol.ReturnsVoid);
    }

    // Why the instance is checked: a delegate runs an instance method without an instance too, where
    // the compiled call throws. Why in here and not where the accessor is called: the compiled call
    // evaluates its arguments before it throws.
    private string BuildInstanceCheckedBind(string delegateType, string bound, int parameterCount, bool returnsVoid)
    {
        string parameters = string.Join(", ", Enumerable.Range(0, parameterCount).Select(index => "__a" + index));
        return "{ " + delegateType + " __bound = " + bound + "; "
            + DelegateFieldName + " = (" + parameters + ") => { "
            + "if (__a0 is null) { throw new global::System.NullReferenceException(); } "
            + (returnsVoid ? "" : "return ") + "__bound(" + parameters + "); }; }";
    }

    // Open-delegate parameter types: declaring type first for instance methods, then each
    // method parameter.
    private static List<ITypeSymbol> EnumerateDelegateParameterTypes(IMethodSymbol methodSymbol)
    {
        List<ITypeSymbol> types = new List<ITypeSymbol>();
        if (!methodSymbol.IsStatic)
        {
            types.Add(methodSymbol.ContainingType);
        }

        foreach (IParameterSymbol parameter in methodSymbol.Parameters)
        {
            types.Add(parameter.Type);
        }

        return types;
    }

    private static string BuildTypeArrayLiteral(IReadOnlyList<ITypeSymbol> types)
    {
        if (types.Count == 0)
        {
            return "new global::System.Type[] { }";
        }

        IEnumerable<string> typeofs = types.Select(type => "typeof(" + TypeDisplay(type) + ")");
        return "new global::System.Type[] { " + string.Join(", ", typeofs) + " }";
    }

    private static string TypeDisplay(ITypeSymbol typeSymbol)
    {
        return typeSymbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
    }

    private static string EscapeStringLiteral(string value)
    {
        return value.Replace("\\", "\\\\").Replace("\"", "\\\"");
    }
}
