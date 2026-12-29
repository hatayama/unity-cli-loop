using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEditor.PackageManager;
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
        private const string RemovedScriptsParamName = "RemovedScripts";

        // Unity's own copies of packages, which no change of a project touches.
        private const string PackageCacheFolder = "/Library/PackageCache/";

        // What the Test Framework itself looks for when it searches assemblies for tests.
        private static readonly string[] TestLibraryNames = { "nunit.framework", "UnityEngine.TestRunner" };

        public static GetScriptAssembliesResponse Execute(JToken paramsToken)
        {
            HashSet<string> namesWithTests = FindAssembliesUsingTestLibraries();
            ILookup<string, Type> typesWithoutScript = FindAssetTypesWithoutScript().ToLookup(
                type => type.Assembly.GetName().Name);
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
                    AssetTypes = FindAssetTypesWithScript(assembly)
                        .Concat(typesWithoutScript[assembly.name])
                        .Select(SourceClassName.Of)
                        .Distinct()
                        .ToArray()
                });
            }

            return new GetScriptAssembliesResponse
            {
                Assemblies = assemblies.ToArray(),
                Packages = FindEditablePackages(),
                RemovedScriptAssemblies = ReadRemovedScripts(paramsToken).Select(FindFormerAssembly).ToArray()
            };
        }

        private static ScriptPackageInfo[] FindEditablePackages()
        {
            return UnityEditor.PackageManager.PackageInfo.GetAllRegisteredPackages()
                .Where(package => package.source == PackageSource.Embedded || package.source == PackageSource.Local)
                .Select(package => new ScriptPackageInfo
                {
                    Name = package.name,
                    Folder = package.resolvedPath.Replace('\\', '/')
                })
                .ToArray();
        }

        private static string[] ReadRemovedScripts(JToken paramsToken)
        {
            return (paramsToken as JObject)?[RemovedScriptsParamName]?.ToObject<string[]>() ?? Array.Empty<string>();
        }

        private static string FindFormerAssembly(string script)
        {
            string assetPath = ToAssetPath(script);
            // Unity tells the assembly from the path alone, and names one for a path outside the project too.
            if (!assetPath.StartsWith("Assets/", StringComparison.Ordinal)
                && !assetPath.StartsWith("Packages/", StringComparison.Ordinal))
            {
                return string.Empty;
            }

            return Path.GetFileNameWithoutExtension(
                CompilationPipeline.GetAssemblyNameFromScriptPath(assetPath) ?? string.Empty);
        }

        // Unity names a script of a package by the package's name, whatever folder the package is in.
        private static string ToPhysicalPath(string source)
        {
            return FileUtil.GetPhysicalPath(source).Replace('\\', '/');
        }

        // Unity recognizes the folder of a package only in an absolute path, and one below Assets only in a relative one.
        private static string ToAssetPath(string path)
        {
            return path.StartsWith("Assets/", StringComparison.Ordinal)
                ? path
                : FileUtil.GetLogicalPath(Path.GetFullPath(path).Replace('\\', '/'));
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

        // Why by script and not by base class: Unity stores a component or a ScriptableObject by its script, so it
        // cannot store one whose class has none, such as the helpers that tests declare inside their fixture.
        private static IEnumerable<Type> FindAssetTypesWithScript(Assembly assembly)
        {
            bool isEditorOnly = (assembly.flags & AssemblyFlags.EditorAssembly) != 0;
            return assembly.sourceFiles
                .Select(AssetDatabase.LoadAssetAtPath<MonoScript>)
                .Where(script => script != null)
                .Select(script => script.GetClass())
                .Where(type => IsStoredScriptableObject(type)
                    || (!isEditorOnly && typeof(MonoBehaviour).IsAssignableFrom(type)));
        }

        // The Editor creates its windows, inspectors, and singletons itself, so no asset holds one.
        private static bool IsStoredScriptableObject(Type type)
        {
            return typeof(ScriptableObject).IsAssignableFrom(type)
                && !typeof(EditorWindow).IsAssignableFrom(type)
                && !typeof(UnityEditor.Editor).IsAssignableFrom(type)
                && !IsConstructedFrom(type.BaseType, typeof(ScriptableSingleton<>));
        }

        private static IEnumerable<Type> FindAssetTypesWithoutScript()
        {
            return TypeCache.GetTypesDerivedFrom<VisualElement>().Concat(FindManagedReferenceTypes());
        }

        // Assets name the class of the object behind such a field, which the code around the field does not.
        private static IEnumerable<Type> FindManagedReferenceTypes()
        {
            return TypeCache.GetFieldsWithAttribute<SerializeReference>()
                .Select(field => FindElementType(field.FieldType))
                .Where(type => type != typeof(object) && !type.IsGenericParameter)
                .Distinct()
                .SelectMany(type => TypeCache.GetTypesDerivedFrom(type));
        }

        private static Type FindElementType(Type type)
        {
            if (type.IsArray)
            {
                return type.GetElementType();
            }

            return IsConstructedFrom(type, typeof(List<>)) ? type.GetGenericArguments()[0] : type;
        }

        private static bool IsConstructedFrom(Type type, Type definition)
        {
            return type.IsGenericType && type.GetGenericTypeDefinition() == definition;
        }
    }
}
