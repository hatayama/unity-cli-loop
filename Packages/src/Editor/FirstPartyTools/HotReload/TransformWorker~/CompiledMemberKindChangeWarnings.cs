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

internal static class CompiledMemberKindChangeWarnings
{
    internal const string CompiledPropertyKindChangeWarningFormat =
        "Compiled property '{0}' was removed or redeclared as a different member kind in the edited source; the compiled member stays until 'uloop compile'.";

    internal const string CompiledEventKindChangeWarningFormat =
        "Compiled event '{0}' was removed or redeclared as a different member kind in the edited source; the compiled member stays until 'uloop compile'.";

    internal sealed class SyntaxKeys
    {
        internal readonly List<string> PropertySyntaxKeys = new List<string>();
        internal readonly List<string> EventSyntaxKeys = new List<string>();
    }

    /// <summary>
    /// What: names compiled properties and events that the edited source deleted or
    /// redeclared as another member kind, even when no method body changed. An override among them
    /// is an unapplied edit as well: compiled code goes on reaching it through the base class.
    /// </summary>
    internal static SyntaxKeys AppendCompiledPropertyOrEventKindChangeWarnings(
        ExplicitImplementationMatcher explicitImplementations,
        CompilationUnitSyntax root,
        SemanticModel semanticModel,
        WorkerTypeHome home,
        List<string> warnings,
        List<string> unappliedEditWarnings)
    {
        SyntaxKeys syntaxKeys = new SyntaxKeys();
        if (home.AssemblySymbol == null)
        {
            return syntaxKeys;
        }

        HashSet<string> seenTypeMetadataNames = new HashSet<string>(StringComparer.Ordinal);
        foreach (BaseTypeDeclarationSyntax typeDeclaration
            in root.DescendantNodes().OfType<BaseTypeDeclarationSyntax>())
        {
            // Why syntax PartialKeyword: the worker compilation sees only this file. A
            // compiled property or event declared in another partial file is absent from
            // the source symbol and would look permanently removed. Locations cannot be
            // used — metadata symbols have no source locations.
            if (typeDeclaration is TypeDeclarationSyntax typedDeclaration
                && typedDeclaration.Modifiers.Any(SyntaxKind.PartialKeyword))
            {
                continue;
            }

            INamedTypeSymbol sourceType = semanticModel.GetDeclaredSymbol(typeDeclaration);
            if (sourceType == null)
            {
                continue;
            }

            string typeMetadataName = ConstDriftCollector.ToReflectionMetadataName(sourceType);
            if (!seenTypeMetadataNames.Add(typeMetadataName))
            {
                continue;
            }

            INamedTypeSymbol compiledType = home.FindCompiledTypeByMetadataName(
                typeMetadataName);
            if (compiledType == null)
            {
                continue;
            }

            AppendMissingCompiledPropertyOrEventWarnings(
                explicitImplementations,
                compiledType,
                sourceType,
                typeMetadataName,
                warnings,
                unappliedEditWarnings,
                syntaxKeys);
        }

        return syntaxKeys;
    }

    internal static void AppendMissingCompiledPropertyOrEventWarnings(
        ExplicitImplementationMatcher explicitImplementations,
        INamedTypeSymbol compiledType,
        INamedTypeSymbol sourceType,
        string typeMetadataName,
        List<string> warnings,
        List<string> unappliedEditWarnings,
        SyntaxKeys syntaxKeys)
    {
        foreach (ISymbol compiledMember in compiledType.GetMembers())
        {
            string warning = TryFormatMissingCompiledPropertyOrEventWarning(explicitImplementations, compiledMember, sourceType);
            if (warning == null)
            {
                continue;
            }

            warnings.Add(warning);
            if (compiledMember.IsOverride)
            {
                unappliedEditWarnings.Add(warning);
            }

            // Why metadata name rather than ToDisplayString: nested types use '+' in syntax
            // keys and '.' in display strings, so parsing the warning text cannot rebuild the key.
            string syntaxKey = typeMetadataName
                + TransformWorkerProgramMarker.AddedFieldKeySeparator
                + compiledMember.Name;
            if (compiledMember is IPropertySymbol)
            {
                syntaxKeys.PropertySyntaxKeys.Add(syntaxKey);
            }
            else
            {
                syntaxKeys.EventSyntaxKeys.Add(syntaxKey);
            }
        }
    }

    internal static string TryFormatMissingCompiledPropertyOrEventWarning(
        ExplicitImplementationMatcher explicitImplementations,
        ISymbol compiledMember,
        INamedTypeSymbol sourceType)
    {
        // Why still check IsImplicitlyDeclared: source-compiled symbols can be implicit.
        // Metadata symbols from the PE almost always report false, so this is best-effort
        // and does not filter compiler-generated members out of the compiled assembly.
        // Why parameters as well as IsIndexer: metadata reports an explicit interface indexer
        // implementation as an ordinary property named after the interface, and the source has no
        // property by that name, so it would be reported as removed on every edit of the file.
        if (compiledMember is IPropertySymbol property
            && !property.IsIndexer
            && property.Parameters.Length == 0
            && !property.IsImplicitlyDeclared
            && !SourceDeclaresProperty(sourceType, property.Name)
            && !explicitImplementations.SourceImplementsSameInterfaceMember(sourceType, property))
        {
            return string.Format(
                CultureInfo.InvariantCulture,
                CompiledPropertyKindChangeWarningFormat,
                sourceType.ToDisplayString() + "." + property.Name);
        }

        if (compiledMember is IEventSymbol compiledEvent
            && !compiledEvent.IsImplicitlyDeclared
            && !SourceDeclaresEvent(sourceType, compiledEvent.Name)
            && !explicitImplementations.SourceImplementsSameInterfaceMember(sourceType, compiledEvent))
        {
            return string.Format(
                CultureInfo.InvariantCulture,
                CompiledEventKindChangeWarningFormat,
                sourceType.ToDisplayString() + "." + compiledEvent.Name);
        }

        return null;
    }

    internal static bool SourceDeclaresProperty(INamedTypeSymbol sourceType, string name)
    {
        foreach (ISymbol member in sourceType.GetMembers(name))
        {
            if (member is IPropertySymbol property && !property.IsIndexer)
            {
                return true;
            }
        }

        return false;
    }

    internal static bool SourceDeclaresEvent(INamedTypeSymbol sourceType, string name)
    {
        foreach (ISymbol member in sourceType.GetMembers(name))
        {
            if (member is IEventSymbol)
            {
                return true;
            }
        }

        return false;
    }
}
