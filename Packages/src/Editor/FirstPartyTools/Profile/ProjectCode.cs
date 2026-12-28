using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor.Compilation;

using CompiledAssembly = UnityEditor.Compilation.Assembly;
using LoadedAssembly = System.Reflection.Assembly;
using PackageInfo = UnityEditor.PackageManager.PackageInfo;
using PackageSource = UnityEditor.PackageManager.PackageSource;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Looks up the code of the running Editor behind the names the Profiler writes. Must be used on the main thread.
    /// </summary>
    internal sealed class ProjectCode : IProfiledCode
    {
        private const BindingFlags DeclaredMembers = BindingFlags.Public | BindingFlags.NonPublic
            | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

        private readonly Lazy<HashSet<string>> _projectAssemblies = new Lazy<HashSet<string>>(FindProjectAssemblies);
        private readonly Dictionary<string, ILookup<string, Type>> _typesByName =
            new Dictionary<string, ILookup<string, Type>>(StringComparer.Ordinal);

        public bool IsProjectAssembly(string assemblyName)
        {
            return _projectAssemblies.Value.Contains(assemblyName);
        }

        public string FindTypeName(string assemblyName, string namespaceName, string typeName, string methodName)
        {
            if (string.IsNullOrEmpty(typeName))
            {
                return null;
            }

            List<Type> named = TypesOf(assemblyName)[typeName]
                .Where(type => IsNamedLikeProfiler(type, namespaceName))
                .ToList();
            // The type of an inherited method can be the derived one, which does not declare it.
            List<Type> declaring = named.Where(type => type.GetMember(methodName, DeclaredMembers).Length > 0).ToList();
            List<Type> candidates = declaring.Count > 0 ? declaring : named;
            return candidates.Count == 1 ? CSharpTypeName.Of(SourceType(candidates[0])) : null;
        }

        // The Profiler writes a nested type without its outer types and without a namespace.
        private static bool IsNamedLikeProfiler(Type type, string namespaceName)
        {
            return string.IsNullOrEmpty(namespaceName)
                ? type.IsNested || string.IsNullOrEmpty(type.Namespace)
                : !type.IsNested && type.Namespace == namespaceName;
        }

        private static Type SourceType(Type type)
        {
            Type source = type;
            while (source.IsNested && source.Name.StartsWith("<", StringComparison.Ordinal))
            {
                source = source.DeclaringType;
            }

            return source;
        }

        private ILookup<string, Type> TypesOf(string assemblyName)
        {
            if (_typesByName.TryGetValue(assemblyName, out ILookup<string, Type> known))
            {
                return known;
            }

            LoadedAssembly assembly = AppDomain.CurrentDomain.GetAssemblies()
                .FirstOrDefault(loaded => loaded.GetName().Name == assemblyName);
            ILookup<string, Type> types = LoadableTypes(assembly).ToLookup(type => type.Name, StringComparer.Ordinal);
            _typesByName.Add(assemblyName, types);
            return types;
        }

        private static IEnumerable<Type> LoadableTypes(LoadedAssembly assembly)
        {
            if (assembly == null)
            {
                return Array.Empty<Type>();
            }

            try
            {
                return assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException exception)
            {
                // One type with a missing reference must not hide the names of all the others.
                return exception.Types.Where(type => type != null);
            }
        }

        private static HashSet<string> FindProjectAssemblies()
        {
            return new HashSet<string>(
                CompilationPipeline.GetAssemblies().Where(IsCompiledFromProject).Select(assembly => assembly.name),
                StringComparer.Ordinal);
        }

        private static bool IsCompiledFromProject(CompiledAssembly assembly)
        {
            string source = assembly.sourceFiles.FirstOrDefault();
            if (source == null)
            {
                return false;
            }

            if (source.StartsWith("Assets/", StringComparison.Ordinal))
            {
                return true;
            }

            PackageInfo package = PackageInfo.FindForAssetPath(source);
            return package != null
                && (package.source == PackageSource.Embedded || package.source == PackageSource.Local);
        }
    }
}
