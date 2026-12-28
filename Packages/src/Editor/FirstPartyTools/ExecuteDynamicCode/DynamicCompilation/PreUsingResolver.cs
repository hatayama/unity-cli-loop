using System.Collections.Generic;
using Debug = UnityEngine.Debug;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Scans wrapped source for potential type identifiers and pre-injects using directives
    /// before the first compilation, avoiding AutoUsingResolver retry loops (~590ms/retry saved).
    /// Only applies to script mode (wrapped source from WrapperTemplate); raw mode is excluded.
    /// </summary>
    internal static class PreUsingResolver
    {
        private static readonly HashSet<string> ExcludedIdentifiers = new(System.StringComparer.Ordinal)
        {
            "abstract", "as", "async", "await", "base", "bool", "break", "byte",
            "case", "catch", "char", "checked", "class", "const", "continue",
            "decimal", "default", "delegate", "do", "double", "else", "enum",
            "event", "explicit", "extern", "false", "finally", "fixed", "float",
            "for", "foreach", "goto", "if", "implicit", "in", "int", "interface",
            "internal", "is", "lock", "long", "namespace", "new", "null", "object",
            "operator", "out", "override", "params", "private", "protected", "public",
            "readonly", "record", "ref", "return", "sbyte", "sealed", "short",
            "sizeof", "stackalloc", "static", "string", "struct", "switch",
            "this", "throw", "true", "try", "typeof", "uint", "ulong", "unchecked",
            "unsafe", "ushort", "using", "var", "virtual", "void", "volatile", "while",
            "yield",
            "String", "Int32", "Int64", "Boolean", "Single", "Double", "Byte",
            "Object", "Void", "Decimal", "Char", "UInt32", "UInt64", "Int16", "UInt16",
            "SByte", "IntPtr", "UIntPtr",
            "Task", "Dictionary", "CancellationToken", "ExecuteAsync", "Execute"
        };

        public static PreUsingResult Resolve(string wrappedSource, AssemblyTypeIndex index)
        {
            Debug.Assert(wrappedSource != null, "wrappedSource must not be null");
            Debug.Assert(index != null, "index must not be null");

            HashSet<string> existingNamespaces = ExtractExistingNamespaces(wrappedSource);
            string userCodeSection = ExtractUserCodeSection(wrappedSource);
            IReadOnlyList<string> candidateTypes = ExtractTypeIdentifiers(userCodeSection);
            string declaredTypes = WrappedDynamicCodeUserSnippetExtractor.ExtractDeclaredTypes(wrappedSource);
            HashSet<string> declaredTypeNames = ExtractDeclaredTypeNames(declaredTypes);
            HashSet<string> qualifiedTypeIdentifiers = ExtractQualifiedTypeIdentifiers(userCodeSection);
            // Unqualified names are not collected from the types: most of them are their own members, which
            // would import unrelated namespaces. AutoUsingResolver adds what the compiler really misses.
            qualifiedTypeIdentifiers.UnionWith(ExtractQualifiedTypeIdentifiers(declaredTypes));

            HashSet<string> namespacesToAdd = new(System.StringComparer.Ordinal);
            List<AutoInjectedNamespace> attributions = new();
            List<string> assemblyReferencesToAdd = new();
            foreach (string typeName in candidateTypes)
            {
                if (declaredTypeNames.Contains(typeName))
                {
                    continue;
                }

                if (!index.IsKnownNamespaceOrLeadingSegment(typeName))
                {
                    List<string> namespaces = index.FindNamespacesForType(typeName);
                    if (namespaces.Count == 1
                        && !existingNamespaces.Contains(namespaces[0])
                        && namespacesToAdd.Add(namespaces[0]))
                    {
                        attributions.Add(new AutoInjectedNamespace(namespaces[0], typeName, true));
                    }
                }

                List<string> assemblyReferences = index.FindAssemblyLocationsForType(typeName);
                if (assemblyReferences.Count == 1)
                {
                    AddAssemblyReferenceIfMissing(assemblyReferencesToAdd, assemblyReferences[0]);
                }
            }

            foreach (string typeName in qualifiedTypeIdentifiers)
            {
                List<string> assemblyReferences = index.FindAssemblyLocationsForIdentifier(typeName);
                if (assemblyReferences.Count == 1)
                {
                    AddAssemblyReferenceIfMissing(assemblyReferencesToAdd, assemblyReferences[0]);
                }
            }

            if (namespacesToAdd.Count == 0)
            {
                return new PreUsingResult(
                    wrappedSource,
                    System.Array.Empty<string>(),
                    assemblyReferencesToAdd,
                    System.Array.Empty<AutoInjectedNamespace>());
            }

            string updatedSource = AutoUsingResolver.InsertUsingDirectives(wrappedSource, namespacesToAdd);
            return new PreUsingResult(updatedSource, namespacesToAdd, assemblyReferencesToAdd, attributions);
        }

        private static HashSet<string> ExtractDeclaredTypeNames(string declaredTypes)
        {
            HashSet<string> names = new(System.StringComparer.Ordinal);
            int position = 0;
            while (position < declaredTypes.Length)
            {
                if (TopLevelTypeDeclarationParser.TryParse(declaredTypes, position, out TopLevelTypeDeclaration declaration))
                {
                    names.Add(declaration.Name);
                    position = declaration.End;
                    continue;
                }

                position = SourceTokenScanner.AdvanceOneToken(declaredTypes, position);
            }

            return names;
        }

        private static HashSet<string> ExtractExistingNamespaces(string source)
        {
            HashSet<string> namespaces = new(System.StringComparer.Ordinal);
            int pos = 0;
            int length = source.Length;

            while (pos < length)
            {
                pos = SourceShaper.SkipWhitespace(source, pos);
                if (pos >= length) break;

                int afterLeadingTrivia = SkipExistingNamespaceLeadingTrivia(source, pos);
                if (afterLeadingTrivia != pos)
                {
                    pos = afterLeadingTrivia;
                    continue;
                }

                TopLevelUsing topLevelUsing = TopLevelUsingParser.Parse(source, pos);
                if (!topLevelUsing.IsDirective)
                {
                    break;
                }

                int semicolonPosition = SourceTokenScanner.FindSemicolon(source, topLevelUsing.OperandPosition);
                if (topLevelUsing.Kind != TopLevelUsingKind.StaticDirective)
                {
                    namespaces.Add(TopLevelUsingParser.ReadDirectiveTarget(source, topLevelUsing, semicolonPosition));
                }

                pos = semicolonPosition + 1;
            }

            return namespaces;
        }

        private static int SkipExistingNamespaceLeadingTrivia(string source, int pos)
        {
            if (source[pos] == '#')
            {
                return SkipToEndOfLine(source, pos);
            }

            // Skip comments that appear before using directives
            int skipped = SourceShaper.AdvanceOneTokenPublic(source, pos);
            return skipped > pos + 1 && !char.IsLetterOrDigit(source[pos]) && source[pos] != '_'
                ? skipped
                : pos;
        }

        internal static IReadOnlyList<string> ExtractTypeIdentifiers(string source)
        {
            List<string> identifiers = new();
            HashSet<string> seen = new(System.StringComparer.Ordinal);
            int pos = 0;
            int length = source.Length;
            bool prevWasDot = false;

            while (pos < length)
            {
                char c = source[pos];

                if (char.IsWhiteSpace(c))
                {
                    pos++;
                    continue;
                }

                int advanced = SourceShaper.AdvanceOneTokenPublic(source, pos);
                if (ShouldSkipTypeIdentifierToken(source, pos, advanced))
                {
                    prevWasDot = false;
                    pos = advanced;
                    continue;
                }

                if (c == '.')
                {
                    prevWasDot = true;
                    pos++;
                    continue;
                }

                if (char.IsLetter(c) || c == '_')
                {
                    pos = ConsumeTypeIdentifierCandidate(source, pos, length, prevWasDot, identifiers, seen);
                    prevWasDot = false;
                    continue;
                }

                prevWasDot = false;
                pos = advanced;
            }

            return identifiers;
        }

        private static bool ShouldSkipTypeIdentifierToken(string source, int pos, int advanced)
        {
            return advanced > pos + 1 && !char.IsLetterOrDigit(source[pos]) && source[pos] != '_';
        }

        private static int ConsumeTypeIdentifierCandidate(
            string source,
            int pos,
            int length,
            bool prevWasDot,
            List<string> identifiers,
            HashSet<string> seen)
        {
            int start = pos;
            while (pos < length && (char.IsLetterOrDigit(source[pos]) || source[pos] == '_'))
            {
                pos++;
            }

            if (!prevWasDot && char.IsUpper(source[start]))
            {
                AddTypeIdentifierCandidate(source, start, pos, length, identifiers, seen);
            }

            return pos;
        }

        private static void AddTypeIdentifierCandidate(
            string source,
            int start,
            int pos,
            int length,
            List<string> identifiers,
            HashSet<string> seen)
        {
            string identifier = source.Substring(start, pos - start);
            if (LooksLikeMemberOrLabel(source, pos, length) || ExcludedIdentifiers.Contains(identifier))
            {
                return;
            }

            if (seen.Add(identifier))
            {
                identifiers.Add(identifier);
            }
        }

        private static bool LooksLikeMemberOrLabel(string source, int pos, int length)
        {
            int next = SourceShaper.SkipWhitespace(source, pos);
            return next < length &&
                (source[next] == ':' ||
                 (source[next] == '=' && (next + 1 >= length || source[next + 1] != '=')));
        }

        internal static HashSet<string> ExtractQualifiedTypeIdentifiers(string source)
        {
            HashSet<string> identifiers = new(System.StringComparer.Ordinal);
            int pos = 0;
            int length = source.Length;
            bool sawDot = false;
            List<string> qualifiedChainParts = new();

            while (pos < length)
            {
                char c = source[pos];

                if (char.IsWhiteSpace(c))
                {
                    pos++;
                    continue;
                }

                int advanced = SourceShaper.AdvanceOneTokenPublic(source, pos);
                if (advanced > pos + 1 && !char.IsLetterOrDigit(source[pos]) && source[pos] != '_')
                {
                    sawDot = false;
                    qualifiedChainParts.Clear();
                    pos = advanced;
                    continue;
                }

                if (c == '.')
                {
                    sawDot = true;
                    pos++;
                    continue;
                }

                if (char.IsLetter(c) || c == '_')
                {
                    int start = pos;
                    while (pos < length && (char.IsLetterOrDigit(source[pos]) || source[pos] == '_'))
                    {
                        pos++;
                    }

                    string identifier = source.Substring(start, pos - start);
                    if (!sawDot)
                    {
                        qualifiedChainParts.Clear();
                        qualifiedChainParts.Add(identifier);
                    }
                    else
                    {
                        qualifiedChainParts.Add(identifier);
                        if (ShouldResolveQualifiedTypeAssembly(qualifiedChainParts))
                        {
                            identifiers.Add(string.Join(".", qualifiedChainParts));
                        }
                    }

                    sawDot = false;
                    continue;
                }

                sawDot = false;
                qualifiedChainParts.Clear();
                pos = advanced;
            }

            return identifiers;
        }

        private static bool ShouldResolveQualifiedTypeAssembly(IReadOnlyList<string> qualifiedChainParts)
        {
            return qualifiedChainParts != null && qualifiedChainParts.Count >= 2;
        }

        private static string ExtractUserCodeSection(string wrappedSource)
        {
            if (WrappedDynamicCodeUserSnippetExtractor.TryExtract(wrappedSource, out string userSnippet))
            {
                return userSnippet;
            }

            return wrappedSource;
        }

        private static int SkipToEndOfLine(string s, int pos)
        {
            while (pos < s.Length && s[pos] != '\n') pos++;
            if (pos < s.Length) pos++;
            return pos;
        }

        private static void AddAssemblyReferenceIfMissing(
            List<string> assemblyReferencesToAdd,
            string assemblyReference)
        {
            if (string.IsNullOrEmpty(assemblyReference))
            {
                return;
            }

            foreach (string existingReference in assemblyReferencesToAdd)
            {
                if (string.Equals(existingReference, assemblyReference, System.StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }
            }

            assemblyReferencesToAdd.Add(assemblyReference);
        }
    }

    /// <summary>
    /// Carries the result data produced by Pre Using behavior.
    /// </summary>
    internal sealed class PreUsingResult
    {
        public string UpdatedSource { get; }

        public IReadOnlyCollection<string> AddedNamespaces { get; }

        public IReadOnlyCollection<string> AddedAssemblyReferences { get; }

        public IReadOnlyList<AutoInjectedNamespace> AddedNamespaceAttributions { get; }

        public PreUsingResult(
            string updatedSource,
            IReadOnlyCollection<string> addedNamespaces,
            IReadOnlyCollection<string> addedAssemblyReferences,
            IReadOnlyList<AutoInjectedNamespace> addedNamespaceAttributions)
        {
            UpdatedSource = updatedSource;
            AddedNamespaces = addedNamespaces;
            AddedAssemblyReferences = addedAssemblyReferences;
            AddedNamespaceAttributions = addedNamespaceAttributions;
        }
    }
}
