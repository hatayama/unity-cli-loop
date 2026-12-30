using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

internal static class SiblingConstDriftCollector
{
    /// <summary>
    /// Parses each changed sibling source and reuses ConstDriftCollector against the compiled
    /// target-types assembly. The edited file is already scanned on its in-memory tree; siblings
    /// are the files TransformWorker's single-file compilation cannot see. Each sibling binds
    /// together with the assembly's global usings it does not declare itself.
    /// </summary>
    internal static List<string> CollectConstDriftWarnings(
        string[] changedSiblingSourcePaths,
        CSharpParseOptions parseOptions,
        IReadOnlyList<MetadataReference> references,
        WorkerTypeHome home,
        IReadOnlyList<UsingDirectiveSyntax> assemblyGlobalUsings)
    {
        List<string> warnings = new List<string>();
        if (changedSiblingSourcePaths == null
            || changedSiblingSourcePaths.Length == 0
            || home.AssemblySymbol == null)
        {
            return warnings;
        }

        for (int index = 0; index < changedSiblingSourcePaths.Length; index++)
        {
            string siblingPath = changedSiblingSourcePaths[index];
            if (string.IsNullOrEmpty(siblingPath) || !File.Exists(siblingPath))
            {
                continue;
            }

            SyntaxTree syntaxTree = ParseSibling(siblingPath, parseOptions);
            CompilationUnitSyntax root = syntaxTree.GetCompilationUnitRoot();
            // Why built per sibling: the sibling may itself be a file that declares global
            // usings, so a tree built for the whole run would repeat those directives here.
            SyntaxTree siblingGlobalUsingTree =
                WorkerGlobalUsingBindingTree.Build(assemblyGlobalUsings, new[] { root }, parseOptions);
            CSharpCompilation siblingCompilation = CSharpCompilation.Create(
                assemblyName: "UloopHotReloadSiblingConstDriftCompilation",
                syntaxTrees: WorkerGlobalUsingBindingTree.Append(new[] { syntaxTree }, siblingGlobalUsingTree),
                references: references,
                options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
            SemanticModel semanticModel = siblingCompilation.GetSemanticModel(
                syntaxTree,
                ignoreAccessibility: true);
            warnings.AddRange(
                ConstDriftCollector.CollectConstDrifts(
                        root,
                        semanticModel,
                        home,
                        new HashSet<string>(StringComparer.Ordinal))
                    .Select(drift => drift.Warning));
        }

        return warnings;
    }

    /// <summary>
    /// Parses the changed sibling files that exist, so a caller can put them into a compilation
    /// of its own.
    /// </summary>
    internal static List<SyntaxTree> ParseChangedSiblings(
        string[] changedSiblingSourcePaths,
        CSharpParseOptions parseOptions)
    {
        List<SyntaxTree> trees = new List<SyntaxTree>();
        if (changedSiblingSourcePaths == null)
        {
            return trees;
        }

        for (int index = 0; index < changedSiblingSourcePaths.Length; index++)
        {
            string siblingPath = changedSiblingSourcePaths[index];
            if (string.IsNullOrEmpty(siblingPath) || !File.Exists(siblingPath))
            {
                continue;
            }

            trees.Add(ParseSibling(siblingPath, parseOptions));
        }

        return trees;
    }

    private static SyntaxTree ParseSibling(string siblingPath, CSharpParseOptions parseOptions)
    {
        string text = File.ReadAllText(
            siblingPath,
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        return CSharpSyntaxTree.ParseText(
            SourceText.From(text, Encoding.UTF8),
            parseOptions,
            path: siblingPath);
    }
}
