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

internal static class CompiledMemberMatcher
{
    internal static CompiledMethodMatch MatchCompiledOrdinaryMethod(
        INamedTypeSymbol compiledType,
        IMethodSymbol sourceMethod)
    {
        IMethodSymbol compiledMethod = FindCompiledOrdinaryMethod(compiledType, sourceMethod);
        if (compiledMethod == null)
        {
            return CompiledMethodMatch.NotFound;
        }

        return ReturnTypesMatch(compiledMethod, sourceMethod)
            ? CompiledMethodMatch.Matched
            : CompiledMethodMatch.ReturnTypeChanged;
    }

    /// <summary>
    /// The compiled ordinary method with the source method's name, arity, static-ness and parameter
    /// types, whatever its return type; null when there is none.
    /// </summary>
    internal static IMethodSymbol FindCompiledOrdinaryMethod(
        INamedTypeSymbol compiledType,
        IMethodSymbol sourceMethod)
    {
        string[] sourceParameterTypeFullNames = sourceMethod.Parameters
            .Select(CecilTypeNames.ToParameterSignatureComparisonName)
            .ToArray();
        foreach (ISymbol member in compiledType.GetMembers(sourceMethod.Name))
        {
            // Why compare Arity: Caller(int) and Caller<T>(int) must not share a compiled match.
            if (member is not IMethodSymbol compiledMethod
                || compiledMethod.MethodKind != MethodKind.Ordinary
                || compiledMethod.Arity != sourceMethod.Arity
                || compiledMethod.IsStatic != sourceMethod.IsStatic
                || compiledMethod.Parameters.Length != sourceParameterTypeFullNames.Length)
            {
                continue;
            }

            bool parametersMatch = true;
            for (int index = 0; index < sourceParameterTypeFullNames.Length; index++)
            {
                if (CecilTypeNames.ToParameterSignatureComparisonName(compiledMethod.Parameters[index])
                    != sourceParameterTypeFullNames[index])
                {
                    parametersMatch = false;
                    break;
                }
            }

            if (parametersMatch)
            {
                return compiledMethod;
            }
        }

        return null;
    }

    /// <summary>
    /// The compiled member that still runs for a field, an event, a constructor, an accessor or an
    /// ordinary method of the edited source. Null when the edit adds the member or changes its
    /// signature, or the type of any but an accessor, which takes it out of the compiled type as well.
    /// </summary>
    internal static ISymbol FindRunningMemberOrNull(INamedTypeSymbol compiledType, ISymbol sourceMember)
    {
        return sourceMember is IMethodSymbol { AssociatedSymbol: IPropertySymbol property } accessor
            ? FindRunningAccessorOrNull(compiledType, accessor, property)
            : compiledType.GetMembers(sourceMember.Name)
                .FirstOrDefault(compiled => IsRunningMemberOf(compiled, sourceMember));
    }

    // Why whatever the type: the compiled property still owns the name when the edit gives it
    // another type, and the patch calls its accessors.
    private static IMethodSymbol FindRunningAccessorOrNull(
        INamedTypeSymbol compiledType,
        IMethodSymbol accessor,
        IPropertySymbol property)
    {
        IPropertySymbol running = compiledType.GetMembers(property.Name)
            .OfType<IPropertySymbol>()
            .FirstOrDefault(compiled => compiled.IsStatic == property.IsStatic
                && compiled.Parameters.Select(CecilTypeNames.ToParameterSignatureComparisonName)
                    .SequenceEqual(property.Parameters.Select(CecilTypeNames.ToParameterSignatureComparisonName)));
        return accessor.MethodKind == MethodKind.PropertyGet ? running?.GetMethod : running?.SetMethod;
    }

    private static bool IsRunningMemberOf(ISymbol compiled, ISymbol source)
    {
        switch (source)
        {
            case IMethodSymbol sourceMethod:
                return compiled is IMethodSymbol compiledMethod
                    && AccessibilityRules.HaveTheSameSignature(compiledMethod, sourceMethod)
                    && ReturnTypesMatch(compiledMethod, sourceMethod);
            case IFieldSymbol sourceField:
                return compiled is IFieldSymbol compiledField
                    && compiledField.IsStatic == sourceField.IsStatic
                    && compiledField.IsConst == sourceField.IsConst
                    && HaveTheSameType(compiledField.Type, sourceField.Type);
            case IEventSymbol sourceEvent:
                return compiled is IEventSymbol compiledEvent
                    && compiledEvent.IsStatic == sourceEvent.IsStatic
                    && HaveTheSameType(compiledEvent.Type, sourceEvent.Type);
            default:
                return false;
        }
    }

    private static bool HaveTheSameType(ITypeSymbol compiled, ITypeSymbol source)
    {
        return CecilTypeNames.ToSignatureComparisonName(compiled) == CecilTypeNames.ToSignatureComparisonName(source);
    }

    internal static bool ReturnTypesMatch(IMethodSymbol compiledMethod, IMethodSymbol sourceMethod)
    {
        if (CecilTypeNames.ToSignatureComparisonName(compiledMethod.ReturnType)
            != CecilTypeNames.ToSignatureComparisonName(sourceMethod.ReturnType))
        {
            return false;
        }

        // Why compare byref flags separately: ToSignatureComparisonName sees only ITypeSymbol, so
        // int F() and ref int F() both become System.Int32. Missing this would transplant
        // the new body onto the old non-byref signature.
        return compiledMethod.ReturnsByRef == sourceMethod.ReturnsByRef
            && compiledMethod.ReturnsByRefReadonly == sourceMethod.ReturnsByRefReadonly;
    }

    /// <summary>
    /// What: matches a source field to a compiled member by name, then reports type,
    /// static/const, or property/event kind drift so callers can skip instead of
    /// rewriting storage.
    /// </summary>
    internal static CompiledFieldMatch MatchCompiledField(
        INamedTypeSymbol compiledType,
        IFieldSymbol sourceField)
    {
        foreach (ISymbol member in compiledType.GetMembers(sourceField.Name))
        {
            if (member is not IFieldSymbol compiledField)
            {
                // Why: a compiled property or event still owns this name. Treating the
                // source field as added would duplicate storage in the side table.
                if (member.Kind == SymbolKind.Property || member.Kind == SymbolKind.Event)
                {
                    return CompiledFieldMatch.MemberKindChanged;
                }

                continue;
            }

            // Why return here: C# field names are unique in a type, so a modifier
            // mismatch is the compiled field, not a miss that should become a store.
            if (compiledField.IsStatic != sourceField.IsStatic
                || compiledField.IsConst != sourceField.IsConst)
            {
                return CompiledFieldMatch.FieldModifiersChanged;
            }

            if (CecilTypeNames.ToSignatureComparisonName(compiledField.Type)
                == CecilTypeNames.ToSignatureComparisonName(sourceField.Type))
            {
                return CompiledFieldMatch.Matched;
            }

            return CompiledFieldMatch.FieldTypeChanged;
        }

        return CompiledFieldMatch.NotFound;
    }

    internal static WorkerReason TryBuildCompiledFieldDeclarationChangeReason(
        CompiledFieldMatch fieldMatch,
        string fieldName)
    {
        if (fieldMatch == CompiledFieldMatch.FieldTypeChanged)
        {
            return WorkerReason.Of(
                HotReloadWorkerReasonCode.AddedFieldFieldTypeChanged,
                fieldName);
        }

        if (fieldMatch == CompiledFieldMatch.FieldModifiersChanged)
        {
            return WorkerReason.Of(
                HotReloadWorkerReasonCode.AddedFieldFieldModifiersChanged,
                fieldName);
        }

        if (fieldMatch == CompiledFieldMatch.MemberKindChanged)
        {
            return WorkerReason.Of(
                HotReloadWorkerReasonCode.AddedFieldMemberKindChanged,
                fieldName);
        }

        return null;
    }
}
