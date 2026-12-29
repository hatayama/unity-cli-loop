using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEngine;
using UnityEngine.UIElements;

using io.github.hatayama.UnityCliLoop.Domain;

namespace io.github.hatayama.UnityCliLoop.Infrastructure
{
    /// <summary>
    /// Tells the CLI which script is compiled into which assembly, and what only the compiled code shows about the
    /// types in them. The CLI reads the rest from the scripts.
    /// </summary>
    internal static class GetScriptAssembliesBridgeCommand
    {
        // Unity's own copies of packages, which no change of a project touches.
        private const string PackageCacheFolder = "/Library/PackageCache/";

        // What the Test Framework itself looks for when it searches assemblies for tests.
        private static readonly string[] TestLibraryNames = { "nunit.framework", "UnityEngine.TestRunner" };

        public static GetScriptAssembliesResponse Execute()
        {
            HashSet<string> namesWithTests = FindAssembliesUsingTestLibraries();
            ILookup<string, string> assetTypes = FindAssetTypes().ToLookup(
                type => type.Assembly.GetName().Name,
                SourceClassName.Of);
            List<ScriptAssemblyInfo> assemblies = new List<ScriptAssemblyInfo>();
            foreach (Assembly assembly in CompilationPipeline.GetAssemblies(AssembliesType.Editor))
            {
                string[] sources = assembly.sourceFiles.Select(ToPhysicalPath).ToArray();
                if (sources.All(IsInPackageCache))
                {
                    continue;
                }

                assemblies.Add(new ScriptAssemblyInfo
                {
                    Name = assembly.name,
                    Sources = sources,
                    References = assembly.assemblyReferences.Select(reference => reference.name).ToArray(),
                    HasTests = namesWithTests.Contains(assembly.name),
                    AssetTypes = assetTypes[assembly.name].Distinct().ToArray()
                });
            }

            return new GetScriptAssembliesResponse { Assemblies = assemblies.ToArray() };
        }

        // Unity names a script of a package by the package's name, whatever folder the package is in.
        private static string ToPhysicalPath(string source)
        {
            return FileUtil.GetPhysicalPath(source).Replace('\\', '/');
        }

        private static bool IsInPackageCache(string source)
        {
            return ("/" + source).Contains(PackageCacheFolder);
        }

        // Why the loaded assemblies: Unity lists the test libraries as references of nearly every script assembly,
        // and only compiled code shows which ones use them.
        private static HashSet<string> FindAssembliesUsingTestLibraries()
        {
            return new HashSet<string>(AppDomain.CurrentDomain.GetAssemblies()
                .Where(assembly => !assembly.IsDynamic && assembly.GetReferencedAssemblies()
                    .Any(reference => TestLibraryNames.Contains(reference.Name)))
                .Select(assembly => assembly.GetName().Name));
        }

        private static IEnumerable<Type> FindAssetTypes()
        {
            return TypeCache.GetTypesDerivedFrom<MonoBehaviour>()
                .Concat(TypeCache.GetTypesDerivedFrom<ScriptableObject>())
                .Concat(TypeCache.GetTypesDerivedFrom<VisualElement>())
                .Where(type => !typeof(EditorWindow).IsAssignableFrom(type)
                    && !typeof(UnityEditor.Editor).IsAssignableFrom(type));
        }
    }
}
